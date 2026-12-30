<#
  Installs Plainsong into MusicBee, or removes it.

    powershell -ExecutionPolicy Bypass -File install.ps1
    powershell -ExecutionPolicy Bypass -File install.ps1 -Uninstall
    powershell -ExecutionPolicy Bypass -File install.ps1 -DataFolder "D:\MusicBee\AppData"

  It copies five files into MusicBee's data folder and nothing else. It does not go online,
  change settings, or touch your music. A file it would replace is kept beside it as .bak.
#>
param(
  [string]$DataFolder,
  [switch]$Uninstall
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path

if (Get-Process -Name 'MusicBee' -ErrorAction SilentlyContinue) {
  Write-Host 'MusicBee is open. Please close it, then run this again.'
  exit 2
}

# Where MusicBee keeps its data: the Microsoft Store version first, then the desktop version.
$found = @()
if ($DataFolder) {
  if (-not (Test-Path -LiteralPath $DataFolder -PathType Container)) { Write-Host "That folder does not exist: $DataFolder"; exit 3 }
  $found = @($DataFolder)
} else {
  if ($env:LOCALAPPDATA) {
    $packages = Join-Path $env:LOCALAPPDATA 'Packages'
    if (Test-Path -LiteralPath $packages) {
      foreach ($p in @(Get-ChildItem -LiteralPath $packages -Directory -Filter '*MusicBee*')) {
        $d = Join-Path $p.FullName 'LocalCache\Roaming\MusicBee'
        if (Test-Path -LiteralPath $d) { $found += $d }
      }
    }
  }
  if ($env:APPDATA) {
    $d = Join-Path $env:APPDATA 'MusicBee'
    if (Test-Path -LiteralPath $d) { $found += $d }
  }
}
if ($found.Count -eq 0) {
  Write-Host 'I could not find MusicBee''s data folder. Open MusicBee once and close it, or pass the folder with -DataFolder.'
  exit 3
}
if ($found.Count -gt 1) {
  Write-Host 'I found more than one MusicBee data folder. Run this again with the one you use:'
  $found | ForEach-Object { Write-Host "  -DataFolder `"$_`"" }
  exit 4
}
$data = $found[0]

$files = @(
  @('install\mb_Plainsong.dll', 'Plugins\mb_Plainsong.dll'),
  @('theme\Plainsong.xml', 'Skins\Plainsong.xml'),
  @('layouts\Plainsong Now Playing.xml', 'Plugins\TheaterMode.Embeded\Plainsong Now Playing.xml'),
  @('layouts\Plainsong Cover.xml', 'Plugins\TheaterMode.Embeded\Plainsong Cover.xml'),
  @('layouts\Plainsong Plain.xml', 'Plugins\TheaterMode.Embeded\Plainsong Plain.xml')
)

if ($Uninstall) {
  foreach ($f in $files) {
    $to = Join-Path $data $f[1]
    if (Test-Path -LiteralPath $to) { Remove-Item -LiteralPath $to; Write-Host "Removed $($f[1])" }
  }
  Write-Host "Done. Your pins, moods and history are still in $(Join-Path $data 'Plainsong'), in case you come back."
  exit 0
}

foreach ($f in $files) {
  $from = Join-Path $here $f[0]
  if (-not (Test-Path -LiteralPath $from)) { Write-Host "Missing from the download: $($f[0]). Nothing was installed."; exit 5 }
}
foreach ($f in $files) {
  $from = Join-Path $here $f[0]
  $to = Join-Path $data $f[1]
  New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
  if ((Test-Path -LiteralPath $to) -and ((Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $from).Hash)) {
    Copy-Item -LiteralPath $to -Destination "$to.bak" -Force
  }
  Copy-Item -LiteralPath $from -Destination $to -Force
  if ($env:OS -eq 'Windows_NT') { Unblock-File -LiteralPath $to }
  Write-Host "Installed $($f[1])"
}
Write-Host ''
Write-Host "Done. Installed in $data"
Write-Host 'Now open MusicBee and choose the skin: menu, Select Skin, Plainsong.'
Write-Host 'Then add the panel: Arrange Panels, and drag "plainsong" to where you want it.'
