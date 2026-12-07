<#
.SYNOPSIS
    Builds artifacts\ByteBough-Setup.exe: publishes the app, then packages it with Inno Setup.
.EXAMPLE
    ./installer/build-installer.ps1 -Version 0.1.0
.NOTES
    Used by GitHub Actions (.github/workflows/ci.yml) and on your own PC. Needs Inno Setup 6
    (winget install JRSoftware.InnoSetup). Works in Windows PowerShell 5.1 and PowerShell 7.
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Version
)

$ErrorActionPreference = 'Stop'

# Both Inno Setup and .NET accept "1.2.3" or "1.2.3-something".
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Version must look like 1.2.3 or 1.2.3-tag, not '$Version'."
}

$repo = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repo 'artifacts'
$publish = Join-Path $artifacts 'publish'

function Find-InnoSetupCompiler {
    $onPath = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

$iscc = Find-InnoSetupCompiler
if (-not $iscc) {
    throw "Inno Setup 6 isn't installed (ISCC.exe not found). Install it with: winget install JRSoftware.InnoSetup"
}

# Start from an empty publish folder so files from an older build never end up in the installer.
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

# Self-contained: the .NET runtime and the Windows App SDK ship inside the app folder,
# so people don't need to install anything else. WinUI doesn't support trimming, so none here.
dotnet publish (Join-Path $repo 'src\ByteBough.App\ByteBough.App.csproj') `
    -c Release -r win-x64 --self-contained "-p:Version=$Version" -o $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

& $iscc "/DAppVersion=$Version" "/DSourceDir=$publish" "/O$artifacts" (Join-Path $PSScriptRoot 'ByteBough.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

Write-Host "Built $(Join-Path $artifacts 'ByteBough-Setup.exe')"
