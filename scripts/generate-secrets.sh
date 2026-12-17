#!/usr/bin/env bash
# Создаёт .env с паролями и приватный ключ JWT для docker compose.
# Существующие файлы не перезаписываются без --force.
set -euo pipefail

cd "$(dirname "$0")/.."

force=0
if [[ "${1:-}" == "--force" ]]; then
  force=1
fi

random_secret() {
  openssl rand -base64 32 | tr '+/' '-_' | tr -d '=\n'
}

if [[ -f .env && $force -eq 0 ]]; then
  echo ".env уже существует, оставляю без изменений."
else
  postgres_password="$(random_secret)"
  seed_password="$(random_secret)"
  grafana_password="$(random_secret)"
  sed \
    -e "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=${postgres_password}|" \
    -e "s|^OPERATOR_SEED_PASSWORD=.*|OPERATOR_SEED_PASSWORD=${seed_password}|" \
    -e "s|^GRAFANA_ADMIN_PASSWORD=.*|GRAFANA_ADMIN_PASSWORD=${grafana_password}|" \
    .env.example > .env
  echo "Создан .env со случайными паролями."
fi

if [[ -f secrets/jwt-signing-key.pem && $force -eq 0 ]]; then
  echo "secrets/jwt-signing-key.pem уже существует, оставляю без изменений."
else
  key_path="$(pwd)/secrets/jwt-signing-key.pem"
  dotnet run --project src/ChatApi/ChatApi.csproj --configuration Release -- \
    --generate-jwt-key "$key_path"
fi

echo "Готово. Запустите: docker compose up --build"
