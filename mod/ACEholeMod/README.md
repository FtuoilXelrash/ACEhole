# ACEholeMod

An ACE server mod that connects the ACEhole server manager to a running server. ACEhole works
without it; the mod adds live data and controls that console commands cannot provide well.

**Version:** 0.1.1

## What It Does

| Feature | Detail |
|---|---|
| Players online | Sends the number of players online and the session limit every 2 seconds |
| Global chat | Sends a world broadcast typed in ACEhole, the same as the `gamecast` command |

It changes nothing in the game on its own and patches no server code. It has no settings.

## Requirements

- An ACE server built for .NET 10
- ACEhole running on the same machine, as the same Windows user

## Building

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

A Windows named pipe called `ACEholeMod`, limited to the current Windows user. No network port is
opened. Each message is one line of JSON.

| Direction | `type` | Fields |
|---|---|---|
| Mod to ACEhole | `hello` | `protocol`, `modVersion`, `features` |
| Mod to ACEhole | `players` | `online`, `max` |
| Mod to ACEhole | `broadcastResult` | `ok` |
| ACEhole to mod | `broadcast` | `text`, up to 500 characters |

Server data is read and changed on the server's world thread. The connection runs in the
background. One manager can connect at a time.
