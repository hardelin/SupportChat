#!/usr/bin/env python3
"""Проверяет конфигурацию мониторинга без запуска Docker."""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


def read(relative: str) -> str:
    path = ROOT / relative
    if not path.is_file():
        raise AssertionError(f"Нет файла: {relative}")
    return path.read_text(encoding="utf-8")


def compose_service(compose: str, name: str) -> str:
    marker = f"  {name}:"
    start = compose.find(marker)
    if start < 0:
        raise AssertionError(f"В compose нет сервиса {name}")
    rest = compose[start + len(marker):]
    match = re.search(r"\n  [a-z_]+:\n", rest)
    return rest[:match.start()] if match else rest


def check_dashboards() -> None:
    dashboards_dir = ROOT / "deploy" / "monitoring" / "grafana" / "dashboards"
    expected = {"overview.json"}
    actual = {path.name for path in dashboards_dir.glob("*.json")}
    if actual != expected:
        raise AssertionError(f"Неожиданный набор дашбордов: {sorted(actual)}")

    required_metrics = (
        "support_chat_conversations_created_total",
        "support_chat_operators_online",
        "support_chat_signalr_connections",
        "support_chat_active_conversations",
        "support_chat_queue_length",
        "pg_stat_database_numbackends",
        "pg_settings_max_connections",
        "pg_stat_activity_count",
        "pg_stat_database_xact_rollback",
        "pg_stat_database_deadlocks",
        "npgsql_pool_connections_max",
        'npgsql_pool_connections{state="used"}',
        "npgsql_pool_pending_requests",
        "process_cpu_seconds_total",
        "process_working_set_bytes",
        "dotnet_total_memory_bytes",
        "process_num_threads",
        "dotnet_collection_count_total",
        "container_spec_cpu_quota",
        "container_spec_cpu_period",
        "container_spec_memory_limit_bytes",
        "container_cpu_cfs_throttled_periods_total",
        "container_cpu_cfs_periods_total",
        "histogram_quantile(0.99",
        "sum by (le, route)",
        "sum by (status)",
    )

    uids: set[str] = set()
    for path in sorted(dashboards_dir.glob("*.json")):
        dashboard = json.loads(path.read_text(encoding="utf-8"))
        uid = dashboard.get("uid")
        if not uid or uid in uids:
            raise AssertionError(f"Повторяющийся или пустой uid в {path.name}")
        uids.add(uid)

        panels = dashboard.get("panels")
        if not isinstance(panels, list) or not panels:
            raise AssertionError(f"Нет панелей в {path.name}")

        panel_ids: set[int] = set()
        titles: set[str] = set()
        expressions: dict[str, int] = {}
        for panel in panels:
            panel_id = panel.get("id")
            if panel_id in panel_ids:
                raise AssertionError(f"Повторяющийся id панели {panel_id} в {path.name}")
            panel_ids.add(panel_id)
            titles.add(panel.get("title", ""))

            for target in panel.get("targets", []):
                expression = target.get("expr", "")
                if not expression:
                    raise AssertionError(f"Пустой запрос в {path.name}, панель {panel_id}")
                if "controller" in expression or "action" in expression:
                    raise AssertionError(f"Лишние метки в {path.name}, панель {panel_id}")
                if panel.get("datasource", {}).get("uid") != "prometheus":
                    raise AssertionError(f"Неверный datasource в {path.name}, панель {panel_id}")
                if expression in expressions:
                    other = expressions[expression]
                    raise AssertionError(
                        f"Дублирующееся выражение в {path.name}: панели {other} и {panel_id}"
                    )
                expressions[expression] = panel_id

        if "Сервер СУБД" not in titles:
            raise AssertionError(f"Нет секции «Сервер СУБД» в {path.name}")

        text = "\n".join(expressions)
        for metric in required_metrics:
            if metric not in text:
                raise AssertionError(f"В дашборде {path.name} нет показателя {metric}")


def check_configs() -> None:
    compose = read("docker-compose.yml")
    for service in ("postgres:", "postgres_exporter:", "prometheus:", "grafana:", "cadvisor:"):
        if service not in compose:
            raise AssertionError(f"В compose нет сервиса {service.rstrip(':')}")
    for port in ("127.0.0.1:9090:9090", "127.0.0.1:3000:3000"):
        if port not in compose:
            raise AssertionError(f"Порт мониторинга должен слушать только loopback: {port}")
    if '"3000:3000"' in compose or '"9090:9090"' in compose:
        raise AssertionError("Порт Grafana или Prometheus опубликован на все интерфейсы")

    postgres_exporter = compose_service(compose, "postgres_exporter")
    for expected in ("DATA_SOURCE_URI:", "DATA_SOURCE_USER:", "DATA_SOURCE_PASS:", "POSTGRES_PASSWORD"):
        if expected not in postgres_exporter:
            raise AssertionError(f"postgres_exporter не берёт данные из окружения: {expected}")
    if "ports:" in postgres_exporter:
        raise AssertionError("postgres_exporter не должен публиковать порт на хост")

    cadvisor = compose_service(compose, "cadvisor")
    for mount in ("/:/rootfs:ro", "/var/run:/var/run:ro", "/var/lib/docker/:/var/lib/docker:ro", "/sys:/sys:ro"):
        if mount not in cadvisor:
            raise AssertionError(f"У cAdvisor нет стандартного монтирования: {mount}")
    if "ports:" in cadvisor:
        raise AssertionError("cAdvisor не должен публиковать порт на хост")
    if "healthcheck:" not in cadvisor or "/metrics" not in cadvisor:
        raise AssertionError("У cAdvisor нет healthcheck на /metrics")

    for service in ("postgres_exporter", "prometheus", "grafana"):
        block = compose_service(compose, service)
        if "healthcheck:" not in block:
            raise AssertionError(f"У сервиса {service} нет healthcheck")

    prometheus = read("deploy/monitoring/prometheus.yml")
    for expected in (
        'targets: ["backend:8080"]',
        'targets: ["cadvisor:8080"]',
        'targets: ["postgres_exporter:9187"]',
        "action: keep",
        "container_spec_cpu_quota",
        "container_spec_cpu_period",
        "container_spec_memory_limit_bytes",
        "container_cpu_cfs_throttled_periods_total",
        "container_cpu_cfs_periods_total",
        "pg_settings_max_connections",
        "pg_stat_database_numbackends",
        "pg_stat_activity_count",
        "pg_stat_database_xact_rollback",
        "pg_stat_database_deadlocks",
    ):
        if expected not in prometheus:
            raise AssertionError(f"В prometheus.yml нет: {expected}")

    gateway = read("deploy/nginx/gateway.conf")
    if "location = /metrics" not in gateway or "return 404;" not in gateway:
        raise AssertionError("Gateway должен закрывать /metrics ответом 404")

    datasource = read("deploy/monitoring/grafana/provisioning/datasources/prometheus.yml")
    if "uid: prometheus" not in datasource or "url: http://prometheus:9090" not in datasource:
        raise AssertionError("Datasource Grafana настроен неверно")

    provider = read("deploy/monitoring/grafana/provisioning/dashboards/dashboards.yml")
    for expected in (
        "/var/lib/grafana/dashboards",
        "allowUiUpdates: false",
        "disableDeletion: false",
    ):
        if expected not in provider:
            raise AssertionError("Провижининг дашбордов Grafana настроен неверно")


def main() -> int:
    try:
        check_dashboards()
        check_configs()
    except (AssertionError, json.JSONDecodeError, OSError) as error:
        print(f"ОШИБКА: {error}", file=sys.stderr)
        return 1

    print("Конфигурация мониторинга корректна.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
