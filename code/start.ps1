# Builds UtilityLab and starts the backend, the agent and the web app, each in its own window.
#   .\code\start.ps1              practise in CS2
#   .\code\start.ps1 -Simulator   try the app without the game
param([switch]$Simulator)
$ErrorActionPreference = 'Stop'

dotnet build "$PSScriptRoot\UtilityLab.slnx" -c Release -v quiet --nologo
if ($LASTEXITCODE -ne 0) { throw 'The build failed. Close windows of an earlier start and try again.' }
if (-not (Test-Path "$PSScriptRoot\frontend\node_modules")) { npm --prefix "$PSScriptRoot\frontend" ci }

function Start-Part($Title, $Folder, $Command) {
    Start-Process powershell -WorkingDirectory "$PSScriptRoot\$Folder" -ArgumentList '-NoExit', '-NoProfile', '-Command', "`$Host.UI.RawUI.WindowTitle = '$Title'; $Command"
}

Start-Part 'UtilityLab backend' 'backend\UtilityLab.Api' 'dotnet run -c Release --no-build'
Start-Part 'UtilityLab agent' 'agent\UtilityLab.Agent' "dotnet run -c Release --no-build -- --Agent:UseSimulator=$Simulator"
Start-Part 'UtilityLab web' 'frontend' 'npm run dev'

for ($i = 0; $i -lt 60; $i++) {
    try { Invoke-WebRequest 'http://localhost:5173/api/maps' -UseBasicParsing -TimeoutSec 2 | Out-Null; Start-Process 'http://localhost:5173'; return }
    catch { Start-Sleep -Milliseconds 500 }
}
Write-Warning 'The app did not answer in time. The reason is in the "UtilityLab backend" window.'
