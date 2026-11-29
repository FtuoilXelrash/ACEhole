# ACEholeMod

An ACE server mod that connects the ACEhole server manager to a running server. ACEhole works
without it; the mod adds live data and controls that console commands cannot provide well.

**Version:** 0.2.0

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

A Windows named pipe called `ACEholeMod`. No network port is opened. Each message is one line of
JSON, at most 4096 bytes.

| Direction | `type` | Fields |
|---|---|---|
| Mod to ACEhole | `hello` | `protocol`, `modVersion`, `features` |
| Mod to ACEhole | `players` | `online`, `max` |
| Mod to ACEhole | `broadcastResult` | `ok` |
| ACEhole to mod | `broadcast` | `text`, up to 500 characters |

Server data is read and changed on the server's world thread. The connection runs in the
background. One manager can connect at a time.

## Security

| Protection | Detail |
|---|---|
| Same user only | The pipe grants access to the Windows user running the server and denies network sign-ins |
| Same machine only | A connection that arrives through the network path is refused, even from this machine |
| Message size | A message over 4096 bytes closes the connection |
| Limited actions | A connected program can read player counts and send a world broadcast of up to 500 characters |

There is no password. Any program run by the same Windows user can connect when ACEhole is not
connected. Connections from a second machine are covered by the first two protections; they have
only been tested from one machine.

## With and Without the Mod

| Feature | Without | With |
|---|---|---|
| Players online and session limit in ACEhole | Not shown | Live |
| Global chat from ACEhole | `gamecast` console command | Sent directly, with failure reported |
| Everything else in ACEhole | Works | Same |
