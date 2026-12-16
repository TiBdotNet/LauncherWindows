<#
.SYNOPSIS
    Construit en local ce que publie une release : dossier autonome, zip portable et installeur Inno Setup.

.EXAMPLE
    .\installer\build.ps1 -Version 1.0.0
    .\installer\build.ps1 -Version 1.0.0 -Rid win-x64,win-arm64,win-x86
    .\installer\build.ps1 -Version 1.0.0 -Rid win-arm64 -NoInstaller

.NOTES
    Écrit dans publish\<rid>\ (fichiers de l'app) et dist\ (zip et setup).
    L'installeur demande Inno Setup 6.3 ou plus récent (ISCC.exe dans le PATH ou à son emplacement habituel).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Version,

    [ValidateSet("win-x64", "win-arm64", "win-x86")]
    [string[]] $Rid = @("win-x64"),

    [switch] $NoInstaller
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$version = $Version.TrimStart("v")
# Version numérique pour les propriétés des fichiers (1.2.0-beta.1 -> 1.2.0)
$fileVersion = ($version -split "[-+]")[0]
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force $dist | Out-Null

function Find-Iscc {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    $found = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $found) { throw "ISCC.exe introuvable : installez Inno Setup 6 (winget install JRSoftware.InnoSetup) ou passez -NoInstaller." }
    return $found
}

foreach ($r in $Rid) {
    $arch = $r.Replace("win-", "")
    # Le projet WinUI attend la plateforme de build correspondante (x64, ARM64, x86).
    $platform = if ($arch -eq "arm64") { "ARM64" } else { $arch }
    $out = Join-Path $root "publish\$r"
    $name = "LauncherWindows-$version-$arch"

    Write-Host "==> $r : publication" -ForegroundColor Cyan
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish (Join-Path $root "src\LauncherWindows.App") -c Release -r $r -p:Platform=$platform `
        --self-contained -p:DebugType=None -p:Version=$version -p:FileVersion=$fileVersion -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish a échoué pour $r" }

    Write-Host "==> $r : zip portable" -ForegroundColor Cyan
    Copy-Item (Join-Path $root "LICENSE") $out
    $zip = Join-Path $dist "$name.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path "$out\*" -DestinationPath $zip

    if (-not $NoInstaller) {
        Write-Host "==> $r : installeur" -ForegroundColor Cyan
        & (Find-Iscc) /Qp "/DAppVersion=$version" "/DFileVersion=$fileVersion" "/DArch=$arch" `
            "/DPublishDir=$out" "/DOutputDir=$dist" (Join-Path $PSScriptRoot "LauncherWindows.iss")
        if ($LASTEXITCODE -ne 0) { throw "Inno Setup a échoué pour $r" }
    }
}

Write-Host "Terminé : $dist" -ForegroundColor Green
Get-ChildItem $dist -File | Where-Object Name -like "LauncherWindows-$version-*" | Format-Table Name, @{ n = "Mo"; e = { [math]::Round($_.Length / 1MB, 1) } }
