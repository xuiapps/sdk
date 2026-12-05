# The same assembly step is used locally and by the Pages workflow.
param([switch]$SkipDocs)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Push-Location $repo
function Invoke-Checked {
    param([string]$Command, [string[]]$Arguments)
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Command failed with exit code $LASTEXITCODE" }
}
try {
    if (-not $SkipDocs) {
        Invoke-Checked dotnet @('tool', 'restore')
        # These directories contain only generated output. Removed API types and
        # renamed pages must not survive from a previous local publish.
        foreach ($generated in @('www/api', '_site')) {
            if (Test-Path $generated) { Remove-Item $generated -Recurse -Force }
        }
        Invoke-Checked dotnet @('test', 'Xui/Tests/Docs/Xui.Tests.Docs.csproj', '--configuration', 'Release')
        Invoke-Checked dotnet @('tool', 'run', 'docfx', '--', 'build', 'docfx.json')
    }
    # Publish does not remove old fingerprinted assets. Clean its dedicated output
    # as well as the site copy so local rebuilds match a fresh CI deployment.
    if (Test-Path 'artifacts/demoapp-wasm') { Remove-Item 'artifacts/demoapp-wasm' -Recurse -Force }
    Invoke-Checked dotnet @('publish', 'Xui/Apps/DemoApp/DemoApp.Browser.csproj', '--configuration', 'Release',
        '-p:RunAOTCompilation=true', '-p:WasmStripILAfterAOT=true', '--output', 'artifacts/demoapp-wasm')

    # Replace generated WASM output so obsolete fingerprinted files cannot survive.
    if (Test-Path '_site/wasm') { Remove-Item '_site/wasm' -Recurse -Force }
    New-Item -ItemType Directory -Force '_site/wasm' | Out-Null
    Copy-Item 'artifacts/demoapp-wasm/wwwroot/*' '_site/wasm' -Recurse -Force
    # Preserve existing bookmarks across the app rename.
    foreach ($alias in @('demoapp.html', 'testapp.html')) {
        Set-Content "_site/wasm/$alias" '<!doctype html><meta charset="utf-8"><meta http-equiv="refresh" content="0;url=./"><title>Xui DemoApp</title><a href="./">Open DemoApp</a>'
    }
    New-Item -ItemType File -Force '_site/.nojekyll' | Out-Null
    Invoke-Checked dotnet @('run', '--project', 'Xui/Docs', '--configuration', 'Release', '--', 'pages', '_site')
} finally { Pop-Location }
