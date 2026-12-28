# Собирает решение Windows, прогоняет тесты и обновляет локальные папки в Build.
# Ключ -Offline оставляет единственный источник пакетов в Source/.packages.
[CmdletBinding()]
param([switch]$Offline)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

# Все проекты проверяем для x64. При первой ошибке прерываем оставшиеся шаги.
function Invoke-ArduionoGamepadDotnet {
    & dotnet @args -p:Platform=x64 -p:UseSharedCompilation=false -m:1
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) завершился с кодом $LASTEXITCODE" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    # Зафиксированные версии зависимостей одинаковы для обычной и автономной сборки.
    $restore = @('restore', 'ArduionoGamepad.sln', '--locked-mode')
    if ($Offline) {
        $restore += @('--source', (Join-Path $PSScriptRoot '.packages'))
    }
    # Готовую папку обновляем только после успешной сборки и всех тестов решения.
    Invoke-ArduionoGamepadDotnet @restore
    Invoke-ArduionoGamepadDotnet build ArduionoGamepad.sln -c Release --no-restore
    Invoke-ArduionoGamepadDotnet test ArduionoGamepad.sln -c Release --no-build --no-restore
    foreach ($project in 'ArduionoGamepad.Host', 'ArduionoGamepad.Tools.OffsetProbe', 'ArduionoGamepad.Desktop') {
        Invoke-ArduionoGamepadDotnet publish "src/$project/$project.csproj" -c Release --no-build --no-restore
    }
    # Примеры лежат отдельно от профилей. Сборка может заменить их следующей версией.
    $examples = Join-Path $PSScriptRoot '../Build/Examples'
    New-Item -ItemType Directory -Path $examples -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Examples/support.rotation.json') -Destination $examples

    # В выпуске аддон лежит отдельно. Ничего не устанавливаем в папку игры.
    $addon = Join-Path $PSScriptRoot '../Build/ArduionoGamepad/AddOns/ArduionoGamepad'
    New-Item -ItemType Directory -Path $addon -Force | Out-Null
    foreach ($name in 'ArduionoGamepad.lua', 'ArduionoGamepad.toc') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot "AddOns/ArduionoGamepad/$name") -Destination $addon
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Examples/character-snapshot.txt') -Destination $examples

    # Пользовательский профиль клиента сохраняется между сборками.
    $config = Join-Path $PSScriptRoot '../Build/ArduionoGamepad/Config'
    New-Item -ItemType Directory -Path $config -Force | Out-Null
    $profile = Join-Path $config 'client-profile.jsonc'
    if (-not (Test-Path -LiteralPath $profile)) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Examples/client-profile.jsonc') -Destination $profile
    }
} finally {
    Pop-Location
}
