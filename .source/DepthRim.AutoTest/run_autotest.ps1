<#
  Runs the in-game test of the "Hunted from Orbit" scenario (DepthRim_HuntedCrew).

  Builds DepthRim and the harness (<RimWorld>\Mods\_DepthRim_AutoTest), then starts RimWorld with its own save-data
  folder (.source\DepthRim.AutoTest\bin\run) so your real mod list, saves and settings are not touched. The game starts
  the scenario by itself, runs the checks, writes the report and quits.

  Report: .source\DepthRim.AutoTest\bin\run\DepthRim_AutoTest_Report.txt
  Usage:  powershell -ExecutionPolicy Bypass -File .source\DepthRim.AutoTest\run_autotest.ps1 [-Seed abc] [-TimeoutMinutes 15] [-Only wreck] [-StartTile 92820] [-CE]
  -StartTile starts at that surface tile (the report of every run names its own) to reproduce a map.
  -CE also loads Combat Extended, to check the 1.7/CE patches.
#>
param(
    [string]$Seed = "depthrimautotest",
    [int]$TimeoutMinutes = 15,
    [string]$Only = "",
    [string]$StartTile = "",
    [switch]$NoModBuild,
    [switch]$CE
)

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$game = (Resolve-Path (Join-Path $here '..\..\..\..')).Path
$exe = Join-Path $game 'RimWorld.exe'
$data = Join-Path $here 'bin\run'
$report = Join-Path $data 'DepthRim_AutoTest_Report.txt'
$userConfig = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Config'

if (Get-Process -Name RimWorld -ErrorAction SilentlyContinue) {
    throw 'RimWorld is running. Close it first: the game locks the mod assemblies.'
}

if (-not $NoModBuild) {
    Write-Host 'Building DepthRim...'
    dotnet build (Join-Path $here '..\DepthRim\DepthRim.csproj') -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'DepthRim build failed.' }
}
Write-Host 'Building the harness...'
dotnet build (Join-Path $here 'DepthRim_AutoTest.csproj') -c Release -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Harness build failed.' }

New-Item -ItemType Directory -Force (Join-Path $data 'Config') | Out-Null
foreach ($stale in @('Saves', 'Config\ModsConfig.xml', 'DepthRim_AutoTest_Report.txt')) {
    $path = Join-Path $data $stale
    if (Test-Path $path) { Remove-Item -Recurse -Force $path }
}
$prefs = Join-Path $userConfig 'Prefs.xml'
if (Test-Path $prefs) { Copy-Item $prefs (Join-Path $data 'Config\Prefs.xml') -Force }

$version = '1.7'
$userMods = Join-Path $userConfig 'ModsConfig.xml'
if (Test-Path $userMods) { $version = ([xml](Get-Content -Raw -Encoding UTF8 $userMods)).ModsConfigData.version }

$mods = @(
    'brrainz.harmony',
    'ludeon.rimworld', 'ludeon.rimworld.royalty', 'ludeon.rimworld.ideology', 'ludeon.rimworld.biotech',
    'ludeon.rimworld.anomaly', 'ludeon.rimworld.odyssey',
    'aoba.framework', 'aoba.deadmanswitch.core', 'aoba.deadmanswitch.expedition',
    'depthrim.core', 'depthrim.autotest'
)
if ($CE) { $mods = $mods[0..6] + 'ceteam.combatextended' + $mods[7..($mods.Count - 1)] }
$dlcs = @('ludeon.rimworld.royalty', 'ludeon.rimworld.ideology', 'ludeon.rimworld.biotech', 'ludeon.rimworld.anomaly', 'ludeon.rimworld.odyssey')

$xml = @('<?xml version="1.0" encoding="utf-8"?>', '<ModsConfigData>', "  <version>$version</version>", '  <activeMods>')
$xml += $mods | ForEach-Object { "    <li>$_</li>" }
$xml += @('  </activeMods>', '  <knownExpansions>')
$xml += $dlcs | ForEach-Object { "    <li>$_</li>" }
$xml += @('  </knownExpansions>', '</ModsConfigData>')
[IO.File]::WriteAllLines((Join-Path $data 'Config\ModsConfig.xml'), $xml, (New-Object Text.UTF8Encoding($false)))

Write-Host "Starting RimWorld (timeout $TimeoutMinutes min)..."
$arguments = @('-quicktest', '-depthrimautotest', "-savedatafolder=$data", "-drreport=$report", "-drseed=$Seed", "-drtimeout=$TimeoutMinutes")
if ($Only) { $arguments += "-dronly=$Only" }
if ($StartTile) { $arguments += "-drstart=$StartTile" }
$process = Start-Process -FilePath $exe -WorkingDirectory $game -ArgumentList $arguments -PassThru
if (-not $process.WaitForExit(($TimeoutMinutes + 2) * 60 * 1000)) {
    Write-Warning 'RimWorld did not quit in time; stopping it.'
    Stop-Process -Id $process.Id -Force
}
Write-Host "RimWorld exited with code $($process.ExitCode)."

# The game rebuilds these caches in its save-data folder on every start; drop them so they do not pile up here.
foreach ($cache in @('ShaderCache', 'TextureCache')) {
    $path = Join-Path $data $cache
    if (Test-Path $path) { Remove-Item -Recurse -Force $path -ErrorAction SilentlyContinue }
}

if (Test-Path $report) {
    Get-Content -Encoding UTF8 $report
} else {
    Write-Warning "No report was written ($report)."
}
