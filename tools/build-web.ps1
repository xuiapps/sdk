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
        Invoke-Checked dotnet @('tool', 'run', 'docfx', '--', 'metadata', 'docfx.json')
        Invoke-Checked dotnet @('tool', 'run', 'docfx', '--', 'build', 'docfx.json')
    }
    # Publish does not remove old fingerprinted assets. Clean its dedicated output
    # as well as the site copy so local rebuilds match a fresh CI deployment.
    if (Test-Path 'artifacts/testapp-wasm') { Remove-Item 'artifacts/testapp-wasm' -Recurse -Force }
    Invoke-Checked dotnet @('publish', 'Xui/Apps/TestApp/TestApp.Browser.csproj', '--configuration', 'Release',
        '-p:RunAOTCompilation=true', '-p:WasmStripILAfterAOT=true', '--output', 'artifacts/testapp-wasm')

    # Replace generated WASM output so obsolete fingerprinted files cannot survive.
    if (Test-Path '_site/wasm') { Remove-Item '_site/wasm' -Recurse -Force }
    New-Item -ItemType Directory -Force '_site/wasm' | Out-Null
    Copy-Item 'artifacts/testapp-wasm/wwwroot/*' '_site/wasm' -Recurse -Force
    # Preserve existing bookmarks to the former TestApp URL.
    Set-Content '_site/wasm/testapp.html' '<!doctype html><meta charset="utf-8"><meta http-equiv="refresh" content="0;url=./"><title>Xui TestApp</title><a href="./">Open TestApp</a>'
    New-Item -ItemType File -Force '_site/.nojekyll' | Out-Null
} finally { Pop-Location }
