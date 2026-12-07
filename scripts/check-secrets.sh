#!/usr/bin/env bash
# Проверяет, что в текущем дереве нет известных секретов и учётных данных
# по умолчанию. История git проверяется отдельно: старые демо-значения
# остаются в ней, поэтому сканер выдаёт предупреждение и требует ротации.
set -uo pipefail

cd "$(dirname "$0")/.."

status=0

scan_tree() {
  local description="$1"
  local pattern="$2"

  if git grep -nI -E -e "$pattern" -- . \
      ':(exclude)*.md' \
      ':(exclude).env.example' \
      ':(exclude)scripts/check-secrets.sh' \
      ':(exclude)scripts/check-secrets.ps1' \
      ':(exclude)package-lock.json' \
      ':(exclude)frontend/package-lock.json'; then
    echo "ОШИБКА: найдены возможные секреты: $description" >&2
    status=1
  fi
}

# Старый демо-пароль не должен вернуться в код или конфигурацию.
scan_tree "известный демо-пароль" 'correct-horse-battery'
# Приватные ключи нельзя коммитить даже в тестовых данных.
scan_tree "приватный ключ" '-----BEGIN [A-Z ]*PRIVATE KEY-----'
# Пароль БД не должен иметь значения по умолчанию в compose/конфигурации.
scan_tree "пароль БД по умолчанию" 'Password=(support_chat|postgres)'
scan_tree "литеральный пароль seed-оператора" '"OperatorPassword"[[:space:]]*:[[:space:]]*"[^"]+"'

if git ls-files --error-unmatch .env >/dev/null 2>&1; then
  echo "ОШИБКА: .env отслеживается git." >&2
  status=1
fi

if [[ -n "$(git ls-files 'secrets/*')" ]]; then
  echo "ОШИБКА: файлы из secrets/ отслеживаются git." >&2
  status=1
fi

history_hits="$(git log --all --oneline -S'correct-horse-battery' -- . | head -n 5)"
if [[ -n "$history_hits" ]]; then
  echo "ПРЕДУПРЕЖДЕНИЕ: в истории git есть старый демо-пароль."
  echo "Он считается скомпрометированным: пароль заменён, история не переписывается."
  echo "$history_hits"
fi

if [[ $status -eq 0 ]]; then
  echo "Секретов в текущем дереве не найдено."
fi

exit $status
