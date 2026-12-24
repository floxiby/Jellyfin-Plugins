# Build the plugin ZIP locally. Requires the .NET 10 SDK.
[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw 'Installez le SDK .NET 10 avant la compilation.'
    }
    function Invoke-Dotnet([string[]]$Arguments) {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw "Échec de dotnet (code $LASTEXITCODE)." }
    }
    Invoke-Dotnet @('build','Jellyfin.Plugin.ServerBranding.csproj','-c','Release')
    $OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
    New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
    $testDir = Join-Path $OutputDirectory 'tests'
    New-Item -ItemType Directory -Force $testDir | Out-Null
    Invoke-Dotnet @('run','--project','Tests/Tests.csproj','-c','Release','--',
        (Join-Path $testDir 'preview.css'),(Join-Path $testDir 'disabled.css'),
        (Join-Path $testDir 'custom.css'),(Join-Path $testDir 'left.css'),
        (Join-Path $testDir 'standard.css'))
    $zip = Join-Path $OutputDirectory 'ServerBranding-0.3.0-TEST.zip'
    $files = @('bin/Release/net10.0/Jellyfin.Plugin.ServerBranding.dll','meta.json','image.png','README.md')
    Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
    Write-Host "Archive compilée : $zip"
    Get-FileHash -Path $zip -Algorithm MD5
    Get-FileHash -Path $zip -Algorithm SHA256
    Write-Host 'Tests du générateur réussis. Vérifier la connexion réelle et les tests Chromium avant publication.'
}
finally { Pop-Location }
