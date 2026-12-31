# Prepares the separate CS2 server copy and starts it with the spike plugin.
# Touches only the server folder, never the game installation used for playing.
param(
    [string]$Server = 'C:\dev\tools\cs2-server',
    [string]$Swiftly = 'C:\dev\tools\swiftlys2-1.6.1\swiftlys2-windows-v1.6.1-with-runtimes',
    [string]$Map = 'de_mirage',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'

$csgo = Join-Path $Server 'game\csgo'
if ($Server -like '*\steamapps\common\*') { throw 'Refusing to modify a Steam library installation.' }
if (-not (Test-Path (Join-Path $Server 'game\bin\win64\cs2.exe'))) { throw "No CS2 server in $Server." }

# 1. SwiftlyS2 files
if (-not (Test-Path (Join-Path $csgo 'addons\swiftlys2\bin'))) {
    Copy-Item (Join-Path $Swiftly 'addons') $csgo -Recurse -Force
}

# 2. Load SwiftlyS2 through gameinfo.gi (a game update restores the original file)
$gameinfo = Join-Path $csgo 'gameinfo.gi'
$text = [IO.File]::ReadAllText($gameinfo)
if ($text -notmatch 'csgo/addons/swiftlys2') {
    $pattern = '(?m)^(?<indent>[ \t]*)Game_LowViolence[ \t]+csgo_lv[^\r\n]*(?<eol>\r?\n)'
    if ($text -notmatch $pattern) { throw 'Unexpected gameinfo.gi format.' }
    $text = [regex]::Replace($text, $pattern, "`$0`${indent}Game`tcsgo/addons/swiftlys2`${eol}", 1)
    [IO.File]::WriteAllText($gameinfo, $text)
}

# 3. Practice settings, executed after the game mode defaults
$cfg = Join-Path $csgo 'cfg'
Copy-Item (Join-Path $PSScriptRoot 'utilitylab.cfg') $cfg -Force
Set-Content (Join-Path $cfg 'gamemode_competitive_server.cfg') 'exec utilitylab.cfg'

# 4. Plugin
$plugin = Join-Path $csgo 'addons\swiftlys2\plugins\UtilityLab.Spike.Plugin'
New-Item -ItemType Directory -Force $plugin | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'UtilityLab.Spike.Plugin\bin\Release\net10.0\*') $plugin -Recurse -Force

if ($PrepareOnly) { return }

# 5. Local-only server. RCON stays off because -usercon and rcon_password are not set.
Push-Location (Join-Path $Server 'game\bin\win64')
try {
    & .\cs2.exe -dedicated -console -condebug -ip 127.0.0.1 -port 27015 -maxplayers 10 `
        +sv_lan 1 +game_type 0 +game_mode 1 +map $Map
}
finally { Pop-Location }
