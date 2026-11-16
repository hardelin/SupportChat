#!/usr/bin/env powershell
#
# Запускает тесты со сбором данных о покрытии кода тестами
# и генерирует HTML-отчёт.
#
# Инструменты обработки покрытия восстанавливаются из манифеста
# .config/dotnet-tools.json командой `dotnet tool restore`.
#
# Интеграционные тесты поднимают PostgreSQL через Testcontainers,
# поэтому для запуска нужен Docker. Если Docker недоступен, задайте
# переменную окружения TEST_POSTGRES_CONNECTION со строкой подключения
# к существующей базе PostgreSQL.
#
# По завершении создаётся HTML-отчёт: tests/coverage-report/index.html

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$ProjectDir = Split-Path -Path $PSScriptRoot -Parent

# Печатает команду, затем запускает её и проверяет код возврата.
function EchoAndCall {
    [CmdletBinding()]
    param (
        [Parameter(Mandatory = $true, Position = 0)]
        [string]$Command,

        [Parameter(ValueFromRemainingArguments = $true)]
        [string[]]$Arguments
    )

    $formattedArgs = ($Arguments | ForEach-Object {
        if ($_ -match '\s|;|=|"') {
            "`"$_`""
        } else {
            $_
        }
    }) -join ' '

    Write-Host "$Command $formattedArgs"

    $LASTEXITCODE = 0
    & $Command $Arguments

    if ($LASTEXITCODE -ne 0) {
        throw "Command '$Command $formattedArgs' failed with exit code $LASTEXITCODE."
    }
}

Push-Location $ProjectDir
try {
    Remove-Item -Path tests/coverage/ -Recurse -ErrorAction Ignore
    Remove-Item -Path tests/coverage-report/ -Recurse -ErrorAction Ignore
    EchoAndCall -- dotnet tool restore
    EchoAndCall -- dotnet test --settings tests/tests.runsettings --collect "XPlat Code Coverage" --results-directory=tests/coverage/
    EchoAndCall -- dotnet tool run dotnet-coverage merge tests/coverage/*/*.xml --output tests/coverage/merged.cobertura.xml --output-format cobertura
    EchoAndCall -- dotnet tool run reportgenerator "-reports:tests/coverage/merged.cobertura.xml" "-targetdir:tests/coverage-report/" "-reporttypes:Html"
}
finally {
    Pop-Location
}
