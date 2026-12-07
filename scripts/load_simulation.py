#!/usr/bin/env python3
"""Симуляция нагрузки на API чата техподдержки.

Скрипт создаёт N виртуальных посетителей, которые заводят диалоги и
переписываются с заданным темпом, а также нескольких операторов, которые
читают список диалогов и сообщения. Работа полностью асинхронная: один
процесс без блокирующих операций выдерживает тысячи одновременных запросов.

Пример запуска:

    python scripts/load_simulation.py --users 50 --interval 4 --duration 600

Каждому виртуальному пользователю по умолчанию назначается собственный
X-Forwarded-For, иначе все запросы с одного адреса упрутся в лимиты частоты,
рассчитанные на реальных клиентов. Внутри docker-compose адрес клиента
проставляет nginx.
"""

from __future__ import annotations

import argparse
import asyncio
import json
import math
import os
import random
import sys
import time
import uuid
from dataclasses import dataclass, field
from typing import Any
from urllib.parse import quote

import aiohttp

PHRASES = [
    "Здравствуйте! Не приходит код подтверждения на почту.",
    "Как изменить адрес доставки в заказе?",
    "Сколько идёт возврат денег за отменённый заказ?",
    "Почему не открывается личный кабинет?",
    "Можно ли оплатить заказ картой при получении?",
    "Как связаться с курьером?",
    "Где посмотреть историю покупок?",
    "Не применяется промокод при оформлении.",
    "Как отменить подписку?",
    "Товар пришёл с браком, что делать?",
]

QUESTION = "код подтверждения"


@dataclass
class Sample:
    method: str
    path: str
    status: int | None
    latency: float
    error: str | None = None


@dataclass
class Recorder:
    samples: list[Sample] = field(default_factory=list)

    def add(self, sample: Sample) -> None:
        self.samples.append(sample)


def make_client_ip(index: int) -> str:
    """Уникальный адрес виртуального клиента в пределах 10.0.0.0/16."""

    return f"10.0.{(index // 250) % 250 + 1}.{index % 250 + 1}"


async def request(
    recorder: Recorder,
    session: aiohttp.ClientSession,
    args: argparse.Namespace,
    method: str,
    path: str,
    *,
    token: str | None = None,
    client_ip: str | None = None,
    body: dict[str, Any] | None = None,
    idempotent: bool = False,
) -> tuple[int | None, Any]:
    headers: dict[str, str] = {}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    if client_ip:
        headers["X-Forwarded-For"] = client_ip
    if idempotent:
        headers["Idempotency-Key"] = str(uuid.uuid4())

    started = time.perf_counter()
    status: int | None = None
    payload: Any = None
    error: str | None = None
    try:
        async with session.request(
            method,
            args.base_url + path,
            headers=headers,
            json=body,
        ) as response:
            raw = await response.read()
            status = response.status
            if raw:
                try:
                    payload = json.loads(raw)
                except json.JSONDecodeError:
                    payload = None
            if response.status >= 400:
                error = raw[:200].decode("utf-8", "replace")
    except asyncio.TimeoutError:
        error = "timeout"
    except aiohttp.ClientError as exc:
        error = f"{type(exc).__name__}: {exc}"

    recorder.add(Sample(method, path, status, time.perf_counter() - started, error))
    return status, payload


async def pause(interval: float, jitter: float, deadline: float) -> None:
    delay = interval * random.uniform(1.0 - jitter, 1.0 + jitter)
    remaining = deadline - time.monotonic()
    if remaining <= 0:
        return
    await asyncio.sleep(min(max(delay, 0.05), remaining))


async def visitor_worker(
    index: int,
    args: argparse.Namespace,
    session: aiohttp.ClientSession,
    recorder: Recorder,
    deadline: float,
) -> None:
    client_ip = None if args.no_spoof_client_ip else make_client_ip(index)
    await asyncio.sleep(random.uniform(0.0, args.ramp_up))

    status, created = await request(
        recorder,
        session,
        args,
        "POST",
        "/v1/conversations",
        client_ip=client_ip,
        body={"text": random.choice(PHRASES), "sourceUrl": args.base_url + "/"},
        idempotent=True,
    )
    if status != 201 or not isinstance(created, dict):
        return

    try:
        conversation_id = created["conversation"]["id"]
        token = created["visitorToken"]
    except (KeyError, TypeError):
        return

    last_message_id: str | None = None
    while time.monotonic() < deadline:
        status, message = await request(
            recorder,
            session,
            args,
            "POST",
            f"/v1/conversations/{conversation_id}/messages",
            token=token,
            client_ip=client_ip,
            body={"text": random.choice(PHRASES)},
            idempotent=True,
        )
        if status == 201 and isinstance(message, dict):
            last_message_id = message.get("id", last_message_id)

        if random.random() < args.read_ratio:
            query = "?limit=50"
            if last_message_id:
                query += f"&after={last_message_id}"
            await request(
                recorder,
                session,
                args,
                "GET",
                f"/v1/conversations/{conversation_id}/messages{query}",
                token=token,
                client_ip=client_ip,
            )

        if random.random() < args.conversation_ratio:
            await request(
                recorder,
                session,
                args,
                "GET",
                f"/v1/conversations/{conversation_id}",
                token=token,
                client_ip=client_ip,
            )

        if random.random() < args.article_ratio:
            await request(
                recorder,
                session,
                args,
                "GET",
                f"/v1/knowledge-base/articles?query={quote(QUESTION)}&limit=3",
                token=token,
                client_ip=client_ip,
            )

        await pause(args.interval, args.jitter, deadline)


async def operator_worker(
    index: int,
    args: argparse.Namespace,
    session: aiohttp.ClientSession,
    recorder: Recorder,
    deadline: float,
) -> None:
    client_ip = None if args.no_spoof_client_ip else make_client_ip(60000 + index)
    await asyncio.sleep(random.uniform(0.0, args.ramp_up))

    status, session_data = await request(
        recorder,
        session,
        args,
        "POST",
        "/v1/operator-sessions",
        client_ip=client_ip,
        body={"email": args.operator_email, "password": args.operator_password},
    )
    if status != 201 or not isinstance(session_data, dict):
        return

    token = session_data.get("token")
    if not token:
        return

    while time.monotonic() < deadline:
        status, page = await request(
            recorder,
            session,
            args,
            "GET",
            "/v1/conversations?limit=20",
            token=token,
            client_ip=client_ip,
        )
        if status == 200 and isinstance(page, dict):
            items = page.get("items") or []
            if items and random.random() < args.read_ratio:
                conversation_id = random.choice(items)["id"]
                await request(
                    recorder,
                    session,
                    args,
                    "GET",
                    f"/v1/conversations/{conversation_id}/messages?limit=50",
                    token=token,
                    client_ip=client_ip,
                )

        await pause(args.operator_interval, args.jitter, deadline)


def percentile(values: list[float], fraction: float) -> float:
    if not values:
        return 0.0
    position = (len(values) - 1) * fraction
    lower = math.floor(position)
    upper = math.ceil(position)
    if lower == upper:
        return values[lower]
    return values[lower] * (upper - position) + values[upper] * (position - lower)


def describe_latency(values: list[float]) -> str:
    if not values:
        return "нет данных"
    ordered = sorted(values)
    return (
        f"среднее {sum(ordered) / len(ordered) * 1000:.1f} мс, "
        f"p50 {percentile(ordered, 0.50) * 1000:.1f}, "
        f"p95 {percentile(ordered, 0.95) * 1000:.1f}, "
        f"p99 {percentile(ordered, 0.99) * 1000:.1f}, "
        f"max {ordered[-1] * 1000:.1f} мс"
    )


def print_report(recorder: Recorder, elapsed: float) -> int:
    samples = recorder.samples
    if not samples:
        print("Запросов не было: проверьте адрес сервиса и параметры запуска.", file=sys.stderr)
        return 1

    successes = [sample for sample in samples if sample.status is not None and sample.status < 400]
    failures = [sample for sample in samples if sample.status is None or sample.status >= 400]
    statuses: dict[str, int] = {}
    for sample in samples:
        key = str(sample.status) if sample.status is not None else "network-error"
        statuses[key] = statuses.get(key, 0) + 1

    print()
    print("=" * 68)
    print("Итоги симуляции нагрузки")
    print("=" * 68)
    print(f"Длительность:          {elapsed:.1f} с")
    print(f"Всего запросов:        {len(samples)}")
    print(f"Успешных (< 400):      {len(successes)}")
    print(f"Ошибочных (>= 400):    {len(failures)}")
    print(f"Пропускная способность: {len(samples) / elapsed:.1f} запросов/с")
    print()
    print("Статусы ответов:")
    for status, count in sorted(statuses.items(), key=lambda item: (-item[1], item[0])):
        print(f"  {status:>14}: {count}")

    print()
    print("Латентность успешных запросов:")
    print(f"  {describe_latency([sample.latency for sample in successes])}")
    print("Латентность всех запросов:")
    print(f"  {describe_latency([sample.latency for sample in samples])}")

    errors: dict[str, int] = {}
    for sample in failures:
        key = f"{sample.method} {sample.path} -> {sample.status}: {sample.error or 'без тела'}"
        key = key[:220]
        errors[key] = errors.get(key, 0) + 1
    if errors:
        print()
        print("Повторяющиеся ошибки:")
        for message, count in sorted(errors.items(), key=lambda item: -item[1])[:5]:
            print(f"  {count}× {message}")

    print("=" * 68)
    return 0


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Симуляция нагрузки на чат техподдержки.",
        formatter_class=argparse.ArgumentDefaultsHelpFormatter,
    )
    parser.add_argument("--base-url", default="http://localhost:8080", help="адрес сервиса")
    parser.add_argument("--users", type=int, default=20, help="число посетителей")
    parser.add_argument("--operators", type=int, default=1, help="число операторов")
    parser.add_argument("--interval", type=float, default=4.0, help="средний интервал между сообщениями, с")
    parser.add_argument(
        "--operator-interval",
        type=float,
        default=5.0,
        help="интервал чтения списка диалогов оператором, с",
    )
    parser.add_argument("--duration", type=float, default=60.0, help="длительность, с")
    parser.add_argument("--ramp-up", type=float, default=5.0, help="разброс старта, с")
    parser.add_argument("--jitter", type=float, default=0.25, help="доля случайного разброса интервала")
    parser.add_argument("--read-ratio", type=float, default=0.5, help="доля отправок с чтением истории")
    parser.add_argument("--conversation-ratio", type=float, default=0.1, help="доля чтений карточки диалога")
    parser.add_argument("--article-ratio", type=float, default=0.05, help="доля поисков по базе знаний")
    parser.add_argument("--timeout", type=float, default=30.0, help="таймаут запроса, с")
    parser.add_argument(
        "--no-spoof-client-ip",
        action="store_true",
        help="не подставлять X-Forwarded-For (все клиенты с одного адреса)",
    )
    parser.add_argument(
        "--operator-email",
        default=os.environ.get("OPERATOR_EMAIL", "anna.petrova@example.com"),
        help="email оператора (или OPERATOR_EMAIL)",
    )
    parser.add_argument(
        "--operator-password",
        default=os.environ.get("OPERATOR_PASSWORD", ""),
        help="пароль оператора; задайте через аргумент или OPERATOR_PASSWORD",
    )
    parser.add_argument("--seed", type=int, default=None, help="зерно генератора случайных чисел")
    args = parser.parse_args(argv)

    if args.users < 0 or args.operators < 0:
        parser.error("--users и --operators не могут быть отрицательными")
    if args.users == 0 and args.operators == 0:
        parser.error("нужен хотя бы один посетитель или оператор")
    if args.operators > 0 and not args.operator_password:
        parser.error("задайте --operator-password или переменную OPERATOR_PASSWORD")
    if args.interval <= 0 or args.operator_interval <= 0 or args.duration <= 0:
        parser.error("интервалы и длительность должны быть положительными")
    if not 0.0 <= args.jitter < 1.0:
        parser.error("--jitter должен быть в диапазоне [0, 1)")
    args.base_url = args.base_url.rstrip("/")
    return args


async def run(args: argparse.Namespace) -> int:
    if args.seed is not None:
        random.seed(args.seed)

    recorder = Recorder()
    deadline = time.monotonic() + args.duration
    connector = aiohttp.TCPConnector(limit=0, ttl_dns_cache=300)
    timeout = aiohttp.ClientTimeout(total=args.timeout)

    print(
        f"Запуск: {args.users} посетителей, {args.operators} операторов, "
        f"интервал {args.interval:g} с, длительность {args.duration:g} с, "
        f"сервис {args.base_url}"
    )

    started = time.monotonic()
    async with aiohttp.ClientSession(connector=connector, timeout=timeout) as session:
        tasks = [
            asyncio.create_task(visitor_worker(index, args, session, recorder, deadline))
            for index in range(args.users)
        ]
        tasks.extend(
            asyncio.create_task(operator_worker(index, args, session, recorder, deadline))
            for index in range(args.operators)
        )
        await asyncio.gather(*tasks, return_exceptions=True)

    return print_report(recorder, time.monotonic() - started)


def main() -> int:
    args = parse_args()
    try:
        return asyncio.run(run(args))
    except KeyboardInterrupt:
        print("\nОстановлено пользователем.", file=sys.stderr)
        return 130


if __name__ == "__main__":
    raise SystemExit(main())
