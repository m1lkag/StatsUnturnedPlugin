# StatsUnturnedPlugin
Tracks player statistics on Unturned servers running RocketMod: playtime, kills (players, zombies, animals), deaths, headshots, accuracy, and items found. Includes /stats, /top, Excel (.xlsx) export, and admin reset commands. No external dependencies.

## Installation
1. Download PlayerStatistics.dll from Releases.
2. Put it into Servers/<server>/Rocket/Plugins/
3. Restart the server.

## Commands
- /stats [name|SteamID] - show statistics
- /top - top players by kills
- /statsexport [all|name|SteamID] - export to Excel
- /statsreset <name|SteamID|all confirm> - reset statistics

## Permissions
- playerstatistics.stats
- playerstatistics.topstats
- playerstatistics.statsexport
- playerstatistics.stats.others
- playerstatistics.statsexport.others
- playerstatistics.statsreset
Or
-stats
-topstats
and admin kommads

## Building
Create a `libs` folder and put these DLLs inside: Assembly-CSharp, UnityEngine, UnityEngine.CoreModule, Rocket.API, Rocket.Core, Rocket.Unturned, com.rlabrecque.steamworks.net. Then run `dotnet build -c Release`.
