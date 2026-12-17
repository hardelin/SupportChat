#!/usr/bin/env python3
"""Проверяет конфигурацию мониторинга без запуска Docker."""

from __future__ import annotations

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent


def read(relative: str) -> str:
    path = ROOT / relative
    if not path.is_file():
        raise AssertionError(f"Нет файла: {relative}")
    return path.read_text(encoding="utf-8")


def check_dashboards() -> None:
    dashboards_dir = ROOT / "deploy" / "monitoring" / "grafana" / "dashboards"
    expected = {"overview.json", "stress-test.json"}
    actual = {path.name for path in dashboards_dir.glob("*.json")}
    if actual != expected:
        raise AssertionError(f"Неожиданный набор дашбордов: {sorted(actual)}")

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
        for panel in panels:
            panel_id = panel.get("id")
            if panel_id in panel_ids:
                raise AssertionError(f"Повторяющийся id панели {panel_id} в {path.name}")
            panel_ids.add(panel_id)

            for target in panel.get("targets", []):
                expression = target.get("expr", "")
                if not expression:
                    raise AssertionError(f"Пустой запрос в {path.name}, панель {panel_id}")
                if "controller" in expression or "action" in expression:
                    raise AssertionError(f"Лишние метки в {path.name}, панель {panel_id}")
                if panel.get("datasource", {}).get("uid") != "prometheus":
                    raise AssertionError(f"Неверный datasource в {path.name}, панель {panel_id}")


def check_configs() -> None:
    compose = read("docker-compose.yml")
    for service in ("prometheus:", "grafana:", "cadvisor:"):
        if service not in compose:
            raise AssertionError(f"В compose нет сервиса {service.rstrip(':')}")
    for port in ("127.0.0.1:9090:9090", "127.0.0.1:3000:3000"):
        if port not in compose:
            raise AssertionError(f"Порт мониторинга должен слушать только loopback: {port}")
    if '"3000:3000"' in compose or '"9090:9090"' in compose:
        raise AssertionError("Порт Grafana или Prometheus опубликован на все интерфейсы")

    prometheus = read("deploy/monitoring/prometheus.yml")
    for expected in ('targets: ["backend:8080"]', 'targets: ["cadvisor:8080"]', "action: keep"):
        if expected not in prometheus:
            raise AssertionError(f"В prometheus.yml нет: {expected}")

    gateway = read("deploy/nginx/gateway.conf")
    if "location = /metrics" not in gateway or "return 404;" not in gateway:
        raise AssertionError("Gateway должен закрывать /metrics ответом 404")

    datasource = read("deploy/monitoring/grafana/provisioning/datasources/prometheus.yml")
    if "uid: prometheus" not in datasource or "url: http://prometheus:9090" not in datasource:
        raise AssertionError("Datasource Grafana настроен неверно")

    provider = read("deploy/monitoring/grafana/provisioning/dashboards/dashboards.yml")
    if "/var/lib/grafana/dashboards" not in provider or "allowUiUpdates: false" not in provider:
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
