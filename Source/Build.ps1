[CmdletBinding()]
param([switch]$Offline)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

function Invoke-SirusDotnet {
    & dotnet @args -p:Platform=x64 -p:UseSharedCompilation=false -m:1
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) завершился с кодом $LASTEXITCODE" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $restore = @('restore', 'Sirus.sln', '--locked-mode')
    if ($Offline) {
        $restore += @('--source', (Join-Path $PSScriptRoot '.packages'))
    }
    Invoke-SirusDotnet @restore
    Invoke-SirusDotnet build Sirus.sln -c Release --no-restore
    Invoke-SirusDotnet test Sirus.sln -c Release --no-build --no-restore
    foreach ($project in 'Sirus.Host', 'Sirus.Tools.OffsetProbe', 'Sirus.Desktop') {
        Invoke-SirusDotnet publish "src/$project/$project.csproj" -c Release --no-build --no-restore
    }
    $examples = Join-Path $PSScriptRoot '../Build/Examples'
    New-Item -ItemType Directory -Path $examples -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Examples/support.rotation.json') -Destination $examples
} finally {
    Pop-Location
}
