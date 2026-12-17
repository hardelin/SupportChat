# Создаёт .env с паролями и приватный ключ JWT для docker compose.
# Существующие файлы не перезаписываются без -Force.
[CmdletBinding()]
param(
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot

function New-RandomSecret {
    $bytes = New-Object byte[] 32
    $generator = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $generator.GetBytes($bytes)
    }
    finally {
        $generator.Dispose()
    }

    return ([Convert]::ToBase64String($bytes) -replace '\+', '-' -replace '/', '_' -replace '=', '')
}

try {
    if ((Test-Path '.env') -and -not $Force) {
        Write-Host '.env уже существует, оставляю без изменений.'
    }
    else {
        $content = [System.IO.File]::ReadAllText('.env.example')
        $content = $content -replace '(?m)^POSTGRES_PASSWORD=.*$', ('POSTGRES_PASSWORD=' + (New-RandomSecret))
        $content = $content -replace '(?m)^OPERATOR_SEED_PASSWORD=.*$', ('OPERATOR_SEED_PASSWORD=' + (New-RandomSecret))
        $content = $content -replace '(?m)^GRAFANA_ADMIN_PASSWORD=.*$', ('GRAFANA_ADMIN_PASSWORD=' + (New-RandomSecret))
        [System.IO.File]::WriteAllText((Join-Path $repoRoot '.env'), $content, [System.Text.UTF8Encoding]::new($false))
        Write-Host 'Создан .env со случайными паролями.'
    }

    $keyFile = Join-Path $repoRoot 'secrets/jwt-signing-key.pem'
    if ((Test-Path $keyFile) -and -not $Force) {
        Write-Host 'secrets/jwt-signing-key.pem уже существует, оставляю без изменений.'
    }
    else {
        & dotnet run --project src/ChatApi/ChatApi.csproj --configuration Release -- --generate-jwt-key $keyFile
        if ($LASTEXITCODE -ne 0) {
            throw "Не удалось создать ключ JWT (код $LASTEXITCODE)."
        }
    }

    Write-Host 'Готово. Запустите: docker compose up --build'
}
finally {
    Pop-Location
}
