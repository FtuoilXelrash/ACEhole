# ACEholeMod

An ACE server mod that connects the ACEhole server manager to a running server. ACEhole works
without it; the mod adds live data and controls that console commands cannot provide well.

**Version:** 0.3.0

## What It Does

| Feature | Detail |
|---|---|
| Server figures | Every 2 seconds: players, session limit, characters, accounts, world name, version, in-game time, landblocks, database queue, memory, mod counts and mods folder |
| Global chat | Sends a world broadcast typed in ACEhole, the same as the `gamecast` command |
| Mod list | Each mod's details, state and commands |
| Mod control | Enable and disable (saved by ACE), start, stop, restart and rescan |
| Patch map | Which server functions each mod patches |
| Players | Online players, a search including offline characters, character and account details, allegiance trees, banned accounts and muted characters |
| Player actions | Ban and unban accounts, mute and unmute characters, message or disconnect an online player |

It changes nothing in the game on its own: players and accounts change only when ACEhole asks. It
patches no server code. It has no settings. It works with any mod.

## Requirements

- An ACE server built for .NET 10
- ACEhole running on the same machine, as the same Windows user

## Building

Building `ACEhole.sln` builds this mod along with ACEhole. To build the mod alone:

```
dotnet build ACEholeMod.csproj -c Release -p:Platform=x64 -p:ACEBinPath=<your ACE server folder>
```

To avoid typing the path, create `ACEholeMod.csproj.user` beside the project. Git ignores it.

```xml
<Project>
  <PropertyGroup>
    <ACEBinPath>C:\ACE</ACEBinPath>
  </PropertyGroup>
</Project>
```

## Installing

Copy `Meta.json` and `ACEholeMod.dll` from `bin\Release` into a folder named `ACEholeMod` inside
the server's mods folder, then start the server.

## Connection

A Windows named pipe called `ACEholeMod`. No network port is opened. Each message is one line of
JSON. Messages sent to the mod are at most 4096 bytes. Connection version 3.

| Direction | `type` | Fields |
|---|---|---|
| Mod to ACEhole | `hello` | `protocol`, `modVersion`, `challenge` |
| ACEhole to mod | `auth` | `proof`: HMAC-SHA256 of the challenge with the key, in base64 |
| Mod to ACEhole | `auth` | `ok`, `error` |
| Mod to ACEhole | `status` | `status` |
| ACEhole to mod | `request` | `id`, `action`, `name`, `text`, `minutes` |
| Mod to ACEhole | `response` | `id`, `ok`, `error`, `data` |

| Actions | `name` | Other fields |
|---|---|---|
| `broadcast` | | `text` |
| `mods`, `patches`, `rescan` | | |
| `enable`, `disable`, `start`, `stop`, `restart` | Mod folder | |
| `players`, `bans`, `mutes` | | |
| `search` | | `text`: part of a character name, account name or IP address |
| `player`, `allegiance` | Character | |
| `account` | Account | |
| `ban` | Account | `minutes`, `text`: reason |
| `unban` | Account | |
| `mute` | Character | `minutes` |
| `unmute` | Character | |
| `message` | Online character | `text` |
| `kick` | Online character | `text`: reason |

Bans, unbans and kicks use the server's own command handlers. A mute sets the same character values
as the `gag` command, with the chosen length.

Server data is read and changed on the server's world thread. The connection runs in the
background. One manager can connect at a time.

## Security

| Protection | Detail |
|---|---|
| Key | The server must be started with the `ACEHOLE_KEY` environment variable, which ACEhole sets to a new random value each time. Nothing is sent or accepted until the other side proves it holds the key |
| Same user only | The pipe grants access to the Windows user running the server and denies network sign-ins |
| Same machine only | A connection that arrives through the network path is refused, even from this machine |
| Message size | A message over 4096 bytes closes the connection |
| Limited actions | Only the actions above. No other console command or file can be reached |
| Player data | Account names, access levels and IP addresses are sent to ACEhole. Passwords are never sent |
| Own protection | This mod cannot be disabled, stopped or restarted through the connection |
| Rescan | Refused while any mod folder has `Meta.json` but no matching DLL, which would stop ACE loading any mod |

A program of the same Windows user that can read another program's memory or environment could
obtain the key. Connections from a second machine have only been tested from one machine.

## With and Without the Mod

| Feature | Without | With |
|---|---|---|
| Server figures in ACEhole | Process and computer only | World, population, version and mod counts too |
| Global chat from ACEhole | `gamecast` console command | Sent directly, with failure reported |
| Mod changes | Saved for the next server start | Applied to the running server |
| Restart, rescan, patches, commands | Not available | Available |
| Players tab | Not available | Available |
| Everything else in ACEhole | Works | Same |
