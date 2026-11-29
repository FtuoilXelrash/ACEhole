ACEhole - ACE Asheron's Call Server Manager
Version 0.0.15
Author: Ftuoil Xelrash
===========================================

A Windows application for managing and supervising a locally-hosted ACE (Asheron's Call
Emulator) Dedicated Server. Replaces the batch-file restart loop with a protected GUI that
launches, monitors, and auto-restarts the server with live console output.

WHAT'S NEW
----------
Version 0.0.15
- Maintenance release. No changes to how the application works.

Version 0.0.14
- Documentation compares ACEhole with and without ACEholeMod and describes the connection security.

Version 0.0.13
- ACEholeMod 0.1.1: only direct connections from the same machine are accepted; connections through the network are refused.
- ACEholeMod 0.1.1: an oversized message closes the connection.

Version 0.0.12
- The Server Status tab shows whether ACEholeMod is connected or not detected.

Version 0.0.11
- New optional server mod, ACEholeMod 0.1.0: Players Online and Max Players update live.
- Global chat now works: it is sent through the mod, or with the gamecast command when the mod is not connected.

Version 0.0.10
- Only one copy of ACEhole can run. Starting it again brings the open window forward.

Version 0.0.9
- Stop and Restart now send a real shutdown command and wait up to 180 seconds for the server to save and exit before force-killing it.
- Server output stays visible while the server shuts down.
- Closing or exiting ACEhole while the server is running now always asks first.

Version 0.0.8
- Removed the Microsoft Store packaging, certification and version scripts, and the store link in the About window.
- Added a versioned backup script.

Version 0.0.7
- Documentation updated with release notes. No changes to how the application works.

Version 0.0.6
- Upgraded to .NET 10.0 to match the ACE server requirement. Building from source
  now needs Visual Studio 2026 and the .NET 10.0 SDK.
- Default paths are now C:\ACE\ACE.Server.exe and C:\ACE\Logs\FULL\ACE_Log.txt.
  Saved settings are not changed.
- The MSIX package version now matches the application version.

QUICK START
-----------
1. Open View -> Settings -> Server Settings
2. Set the ACE Executable path (default: C:\ACE\ACE.Server.exe)
3. Set the Log File Path (default: C:\ACE\Logs\FULL\ACE_Log.txt)
4. Click Start Server

KEY FEATURES
------------
- Live console output from ACE.Server.exe via log file tailing
- Console Commands bar - send stdin commands to the server
- Global Chat bar - send broadcast messages to all players
- Optional ACEholeMod server mod for live player counts
- Process supervision with crash detection and auto-restart
- Server Status tab with process metrics (PID, RAM, CPU, Uptime)
- 2-row status bar: Players Online | State, Uptime, Memory
- MODs tab placeholder (MOD management coming in future versions)
- Server Configuration tab placeholder (for future use)
- Settings dialog with position memory and dark mode support
- Log Viewer with live tail and date navigation
- System tray integration

SETTINGS
--------
Server Settings (Paths):
  ACE Executable  - Full path to ACE.Server.exe
  Log File Path   - Full path to ACE log file to tail

Server Settings (Cycles):
  Auto-restart on crash - Restart server after unexpected exit
  Crash restart delay   - Seconds to wait before restarting

In data\config.json only:
  StopTimeoutSecs       - Seconds Stop and Restart wait for the server to exit
                          before force-killing it (default 180, minimum 30)

ACEHOLEMOD (OPTIONAL)
---------------------
A server mod that gives ACEhole live data from the server. Install its folder
in the ACE server's mods folder. ACEhole works without it.

                              Without the mod        With the mod
Start, stop, restart          Yes                    Same
Console, logs, commands       Yes                    Same
Memory, CPU, uptime           Yes                    Same
Players Online / Max          Shows --               Live
Global chat                   gamecast command       Sent directly

The Server Status tab shows Mod: Connected or Not detected.

Security:
- No network port is opened. A Windows named pipe is used.
- Only the Windows user running the server can connect, and only directly from
  that machine. Connections through the network are refused.
- There is no password. Another program run by the same user could connect in
  place of ACEhole, read player counts and send a world broadcast, nothing else.
- One connection at a time. Oversized messages close the connection.

For full documentation see docs\ACEhole.html

REQUIREMENTS
------------
- Windows 10 or higher
- .NET 10.0 Runtime
- ACE Dedicated Server installed and configured

BUILD FROM SOURCE
-----------------
- Visual Studio 2026 or later
- .NET 10.0 SDK
- Open ACEhole.sln and build
