#!/usr/bin/env bash
# Проверяет уязвимые зависимости .NET и npm. Возвращает ненулевой код,
# если найдены уязвимости высокого или критического уровня.
set -euo pipefail

cd "$(dirname "$0")/.."

json_file="$(mktemp)"
trap 'rm -f "$json_file"' EXIT

dotnet list Chat.slnx package --vulnerable --include-transitive --format json > "$json_file"

python3 - "$json_file" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as source:
    data = json.load(source)

found = []

def walk(node):
    if isinstance(node, dict):
        vulnerabilities = node.get("vulnerabilities")
        if isinstance(vulnerabilities, list) and vulnerabilities:
            found.append((node.get("id", "unknown"), vulnerabilities))
        for value in node.values():
            walk(value)
    elif isinstance(node, list):
        for value in node:
            walk(value)

walk(data)

if found:
    for package, vulnerabilities in found:
        print(f"Уязвимый пакет: {package}")
        for item in vulnerabilities:
            print(f"  {item.get('severity', '?')}: {item.get('advisoryUrl', '')}")
    sys.exit(1)

print("Уязвимых NuGet-пакетов не найдено.")
PY

echo "Проверка npm..."
(
    cd frontend
    npm audit --audit-level=high
)
