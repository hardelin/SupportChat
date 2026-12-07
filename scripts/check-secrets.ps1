# Проверяет, что в текущем дереве нет известных секретов и учётных данных
# по умолчанию. История git проверяется отдельно: старые демо-значения
# остаются в ней, поэтому сканер выдаёт предупреждение и требует ротации.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot

$status = 0

function Invoke-GitGrep {
    param(
        [Parameter(Mandatory = $true)][string]$Description,
        [Parameter(Mandatory = $true)][string]$Pattern
    )

    $output = & git grep -nI -E -e $Pattern -- . ':(exclude)*.md' ':(exclude).env.example' ':(exclude)scripts/check-secrets.sh' ':(exclude)scripts/check-secrets.ps1' ':(exclude)package-lock.json' ':(exclude)frontend/package-lock.json' 2>$null
    if ($LASTEXITCODE -eq 0) {
        Write-Host "ОШИБКА: найдены возможные секреты: $Description" -ForegroundColor Red
        $output | ForEach-Object { Write-Host "  $_" }
        $script:status = 1
    }
    elseif ($LASTEXITCODE -gt 1) {
        throw "git grep завершился с кодом $LASTEXITCODE."
    }
}

Invoke-GitGrep 'известный демо-пароль' 'correct-horse-battery'
Invoke-GitGrep 'приватный ключ' '-----BEGIN [A-Z ]*PRIVATE KEY-----'
Invoke-GitGrep 'пароль БД по умолчанию' 'Password=(support_chat|postgres)'
Invoke-GitGrep 'литеральный пароль seed-оператора' 'OperatorPassword[[:space:]]*:[[:space:]]*"?[A-Za-z0-9]'

$trackedFiles = @(& git ls-files)
if ($trackedFiles -contains '.env') {
    Write-Host 'ОШИБКА: .env отслеживается git.' -ForegroundColor Red
    $script:status = 1
}

if ($trackedFiles | Where-Object { $_ -like 'secrets/*' }) {
    Write-Host 'ОШИБКА: файлы из secrets/ отслеживаются git.' -ForegroundColor Red
    $script:status = 1
}

$historyHits = & git log --all --oneline -S'correct-horse-battery' -- . | Select-Object -First 5
if ($historyHits) {
    Write-Host 'ПРЕДУПРЕЖДЕНИЕ: в истории git есть старый демо-пароль.' -ForegroundColor Yellow
    Write-Host 'Он считается скомпрометированным: пароль заменён, история не переписывается.'
    $historyHits | ForEach-Object { Write-Host "  $_" }
}

if ($script:status -eq 0) {
    Write-Host 'Секретов в текущем дереве не найдено.'
}

Pop-Location
exit $script:status
