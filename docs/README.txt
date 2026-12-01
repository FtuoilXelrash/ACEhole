ACEhole 0.0.47
==============

A Windows Forms application for managing and supervising a locally-hosted ACE (Asheron's Call
Emulator) Dedicated Server. Replaces the batch-file restart loop with a protected GUI that launches,
monitors, and auto-restarts the server — with live console output and process supervision.

FEATURES
========

- Server Console — Live output from ACE.Server.exe read directly from the ACE log file,
  color-coded by message type (joins, leaves, chat, errors, warnings, saves, mods). Reads both
  ACE log formats: Serilog, and log4net from older servers.
  - Follows the numbered file ACE starts when a log is full, such as ACE_Log_001.txt.
  - Console Commands bar — Send any server console command via stdin.
    Responses appear in the console. In-memory history (last 50) in the dropdown.
  - Global Chat bar — Send a global broadcast message to all in-game players, through
    ACEholeMod when it is connected, otherwise with the gamecast command. In-memory history (last 50).
  - Consecutive identical lines are collapsed into a suppression notice to keep the console
    readable. Toggleable in Settings → General.
  - Console trim prevents memory growth over days of uptime (circular buffer, 5 000-line cap).

- Process Supervision — Launch, stop, and restart ACE.Server.exe from the toolbar.
  - An unexpected exit is recorded with its reason, such as a stack overflow.
  - A flood of server error lines is summarised in the console, and its start is saved in
    logs\ServerErrors.
  - While the server is stopping, the Stop button becomes Force Stop, which ends a server that does
    not finish. Anything it has not saved is lost.
  - Crash detection via Process.Exited; configurable auto-restart delay (replaces the batch
    goto :start loop entirely).
  - Close prompt when the server is running: Hide to Tray · Stop Server and Exit · Cancel
  - No command-line arguments are passed — ACE reads all configuration from its own config files.

- Server Status Tab — Live figures in six groups:
  - Server — state, world, version, uptime, mod status, log file status
  - Server Process — process ID, CPU, memory in use, private memory, managed heap, threads
  - This Computer — CPU, total and available memory, free space on the server drive, network rates
  - Population — players online, session limit, characters, accounts
  - World — in-game time, loaded landblocks, database queue
  - MODs — installed, running, off, failed to load
  - World, version, population, managed heap and MOD figures need ACEholeMod.

- Players Tab — Online players, a search that includes offline characters, banned accounts and muted
  characters, with action buttons. Needs ACEholeMod. See Players Tab.

- MODs Tab — Manage the server's mods. See MODs Tab.

- Backups Tab — Back up databases and server files, by hand or on a schedule. See
  Backups Tab.

- Server Configuration Tab — View and change the server's Config.js. See
  Server Configuration Tab.

- Always-visible Status Bar — 2-row panel at the bottom of every tab:
  - Row 1: Players Online
  - Row 2: State · Uptime · Memory — version right-aligned
  - Values green when populated, orange when zero, gray when server is stopped.

- System Tray Integration — Minimize to tray. Right-click context menu: Open / Exit.
  Double-click icon to restore.

- Window Settings — Per-window always-on-top and show-in-taskbar options in Settings →
  Windows tab. Settings dialog remembers its last position.

- Window Position Memory — Saves and restores position and size. Multi-monitor safe with
  automatic centering if position is off-screen.

- Dark Mode Support — Light / Dark / System theme (follows Windows setting). Configure in
  View → Settings → General.

- Portable — Settings, backup jobs, logs and mod backups stay in ACEhole's own folder, beside ACEhole.exe. Keep
  it in a folder you can write to, not Program Files. Settings left in %LocalAppData%\ACEhole by an
  earlier version are copied across at the first start if there is no data folder yet.

- JSON Configuration — All settings in data/config.json.
  - Export Config and Import Config for full backup and restore.
  - Auto-migration adds new settings on upgrade without losing existing values.

- Log Colors — Configurable color swatches for every console line type (Joins/Leaves, Chat,
  Errors, Warnings, Saves, MODs, Default) plus App log level colors (INFO/WARN/ERROR/DEBUG).

- Notifications — Tray balloon notifications (server start/stop) and sound alerts
  (server_start.wav / server_stop.wav). Configure in View → Settings → Notifications.

- Log Files — App log (global, always active) and Console log (per-session server output).
  - Rotation by size (configurable), cleanup by file count, optional debug logging.
  - Floating Log Viewer window (Log Files toolbar button or View → Log Files): browse App
    and Console logs by date with live tail (real-time updates, color-coded, smart auto-scroll).

PLAYERS TAB
===========

Needs ACEholeMod and a server started from ACEhole.

List    Shows                                            Buttons
------  -----------------------------------------------  ---------------------------------
Online  Name, level, account, IP address, location and   Message, Mute, Kick, Ban
        time online
Search  Characters, online or offline, found by          Message, Mute, Kick, Ban
        character name, account name or IP address. Up
        to 200 at a time
Banned  Account, reason, when it was banned, when the    Add Ban, Change Ban, Unban
        ban ends and who banned it
Muted   Character, level, account, time left and         Mute by Name, Change Time, Unmute
        whether it is online

Select a row to see it on the right:

- Details — status, level, race, location, PK status, allegiance and rank, mute, IP address, and the
  account's ID, access level, dates, last IP address, login count and ban.
- Allegiance — the tree from the monarch down, including offline members. It opens at the selected
  character with everyone under it, shows how many are under each member and marks who is online.
  Double-click a name to show that character.
- Account Characters — every character on the account, including deleted ones. Double-click one to
  show it.

Things to know:

- A ban applies to a whole account and disconnects anyone playing on it. A mute applies to one character.
- Ban lengths run from an hour to permanent, or any length you enter. Changing a ban starts it again from
  now, and the server records it as made from the console.
- A mute counts down only while the character is online.
- A message is seen only by the player it is sent to. Message and Kick need the player to be online.
- The server shows current bans and mutes only. It keeps no history of earlier ones.
- Every action is written to the console and the application log.
- Untick Allow actions to make the tab view only.
- IP addresses are shown. Take care when sharing screenshots.

MODS TAB
========

The mods folder is found from ModsDirectory in the server's Config.js, or from the running
server. It works with any ACE mod.

Feature             What it does                        Needs the mod and a running server
------------------  ----------------------------------  ----------------------------------
Dashboard           Every mod with version, state,      No
                    author and description; flags
                    folders ACE cannot load
Enable and disable  Live on a running server.           No
                    Otherwise saved in Meta.json for
                    the next start
Restart and rescan  Restarts one mod, or has ACE        Yes
                    rescan the folder
Settings            Edit Settings.json in a form or as  Only Save and Apply
                    text, with Save, Save and Apply
                    and Undo Last Save
Log                 Server log entries that name the    No
                    mod, problems in red
Patches             The server functions the selected   Yes
                    mod changes
Conflict Radar      Functions changed by more than one  Yes
                    mod. Check marks those a mod can
                    skip or rewrite; Mark Reviewed
                    clears ones you have looked at
Commands            The mod's commands. Double-click    Yes
                    puts one in the console box
Install Zip         Installs or updates a mod, keeping  No
                    its settings and on or off choice
Roll Back           Returns a mod to a version saved    No
                    before an install or roll back
Profiles            Saves which mods are enabled and    No
                    applies that set again

Things to know:

- A mod runs code inside the server. Install only mods you trust.
- Rescan restarts every running mod. It is refused while a mod folder has no matching DLL, because
  that stops ACE from loading any mod.
- A zip must hold one mod: Meta.json and the matching DLL, at the top or in one folder.
- If a file is in use during an install or roll back, nothing is changed. Stop the server and retry.
- Saving settings from the form removes comments in the file. The text view keeps them.
- ACEholeMod cannot be turned off or restarted from ACEhole.
- Conflict Radar shows shared functions. Sharing is not proof of a conflict.
- A reviewed function returns to Check if a patch on it is added, removed, renamed or changes type.
  A code change inside an existing patch is not detected.
- Build or staging scripts that replace Meta.json also reset the on or off choice.
- Mod backups, profiles and reviewed functions are kept in ACEhole's data folder.

BACKUPS TAB
===========

Each backup job makes one zip of the things you tick, runs by hand or on a schedule, and keeps as many
old backups as you ask for.

A job can include     What is saved
--------------------  --------------------------------------------------------------------
Databases you choose  One SQL file each, using a login from Config.js
Server folder         The ACE server folder, including Config.js, without the mods folder
                      and DAT files
Mods folder           The folder ACE loads mods from
DAT files             The .dat files in the folder Config.js names
Extra folders         Any other folders you list

First use:

1. Choose Add Job, name it, pick a backup folder and tick what to include.
2. For databases, open Backup Settings and choose mysqldump.exe or mariadb-dump.exe, which
   comes with your database server. Find looks where the database service is installed.
3. In the job, Choose the databases. A new job starts with the three Config.js names.
4. Select the job and choose Run Now to check it.

The database list shows every database the Config.js logins can see, including custom ones, and marks
those Config.js uses. The database server's own information_schema, mysql, performance_schema
and sys are not listed. Reading the list needs mysql.exe or mariadb.exe beside the dump tool.

Options for each job:

- Schedule — only when you choose, every few minutes, hourly, daily or weekly on chosen days. A run
  missed while ACEhole was closed can be made up at the next start.
- Leave out — names or patterns to skip, such as Logs or *.bak.
- Retention — keep a number of days, a number of backups, or both. Both start at 0, which keeps
  every backup. Old backups are removed only after a new one succeeds.
- Stop the server — warns players, stops the server, backs up and starts it again. A server that was
  already stopped stays stopped.
- Run this job before server start-up — the server waits for the backup, then starts.
- Run this job after server shutdown — runs once the server has exited. A restart waits for it.
- Alerts — tray messages on failure or success.

Start-up and shutdown jobs:

- Both options are off for a new job. A job can use them with a schedule, or with Only when I choose.
- They run for Start, Stop and Restart in ACEhole, including Manual and Scheduled Restarts. They do not
  run for a crash and auto-restart, for a shutdown started in the console or in game, when Windows is
  shutting down, or around a backup job that stops the server.
- A restart runs a job once, even with both ticked.
- The server still starts if a backup fails. Several jobs run one after another.
- To skip one, select it on the Backups tab and choose Cancel. Stop Server calls off a start that
  is waiting.
- Stop Server and Exit waits for the shutdown backups. Close ACEhole again to skip them.
- Disabled jobs do not run. Pausing schedules does not affect these.
- A job that stops the server cannot use them.

Things to know:

- Scheduled backups run only while ACEhole is open. There is no background service.
- ACEhole and the database server must be on the same machine as ACE, with Config.js in the server
  folder.
- A backup made while the server runs holds what ACE has saved to the database so far.
- A database created later is not added to a job until you choose it.
- A database that needs a login Config.js does not hold cannot be listed or backed up.
- A failed database dump fails the whole backup. Files that are locked are skipped and listed in the
  job log.
- The Start button is unavailable while a job has the server stopped.
- A job that stops the server works only on a server ACEhole started, or on a stopped one.
- Failed scheduled backups are retried. Set this in Backup Settings.
- Backups are not encrypted. They can hold passwords and player data, so keep the backup folder private.
- ACEhole does not restore backups.

Files in the backup folder, for a job called Nightly:

    Nightly.log                              one line for each run
    Nightly\Nightly_MM-dd-yyyy_HH-mm-ss.zip  databases\, server\, mods\, dat\ and folders\

SERVER CONFIGURATION TAB
========================

Server Config
-------------

Lists every setting in the server's Config.js, including any a custom server adds.

- Search narrows the list, and the box below it shows the comment the file holds for the selected
  setting.
- Double-click a value to change it, then Save Changes. Only the changed values are rewritten, so
  comments and layout are kept.
- A value must keep its kind: a number stays a number, and true or false stays true or false.
- Passwords are hidden. Tick Show passwords to see or change them.
- Refresh reads the file again. The tab also says when the file changed after the server started.
- Undo Last Save puts the file back as it was before the last save made here. The last 20 copies are
  kept in data\configbackups; they hold your passwords.
- Adding or removing settings or list entries needs a text editor.
- The server reads Config.js when it starts, so restart it to apply changes.

Server Restarts: Manual Restart
-------------------------------

- Restart warns players for the minutes you set (5 by default), with an optional message. ACE shows
  its own countdown, shuts down, and ACEhole starts it again. This is not treated as a crash.
- It is available once the server reports in its log that it has finished starting. If the server does
  not confirm the countdown within 30 seconds, the restart is cancelled and you are told.
- A server that stops with an error during the countdown is treated as a crash, not as the restart.
- Restart Now ends a running countdown and restarts at once.
- Cancel Restart works until the countdown ends. ACE's usual shutdown delay from Config.js is put
  back. A cancel typed in the console or in game is noticed too.
- Stop Server during a countdown ends it first, then stops the server.

Server Restarts: Scheduled Restarts
-----------------------------------

Add restarts by day and time, each with its own warning time and message. The server restarts at the time
shown, and the warning counts down before it. Cancel Restart stops the one counting down.

- Restarts happen only while ACEhole is open and the server is running.
- A missed restart is not made up. One is also skipped if a countdown is already running or a backup has
  the server stopped, and the console says why.
- These are separate from backup jobs.

ACEHOLEMOD (OPTIONAL)
=====================

A small ACE server mod that connects ACEhole to the running server. ACEhole works without it.
Installation and building: source/ACEholeMod (source/ACEholeMod/README.md). Update the mod and ACEhole
together.

Feature                       Without the mod                With the mod
----------------------------  -----------------------------  -----------------------------
Start, stop, restart and      Yes                            Same
crash restart
Server console, log files     Yes                            Same
and console commands
Process and computer figures  Yes                            Same
World, version, population    Shows --                       Live, updated every 2 seconds
and mod counts
Players tab: player lists,    No                             Yes
allegiance tree, bans,
mutes, messages and kicks
Global chat                   Typed into the server console  Sent directly, and a failure
                              as gamecast                    is reported
Mod list, settings, log,      Yes, changes apply at the      Live
install, roll back, profiles  next start
Restart, rescan, patches,     No                             Yes
conflict radar, commands

The Server Status tab shows Connected or Not detected while the server runs.

Security
--------

- No network port or web address is opened. ACEhole and the mod use a Windows named pipe.
- Only the Windows user running the server can connect, and only directly from that machine.
  Connections through the network are refused.
- ACEhole makes a new random key each time it starts the server and hands it to that server only.
  A program must prove it holds the key before the mod gives it anything or accepts a request. A
  server started any other way accepts no connection.
- A program that runs as the same Windows user and can read another program's memory or environment
  could still obtain the key.
- A connected program can read server figures, send a world broadcast, list mods and patches, and
  enable, disable, restart or rescan mods.
- It can read player, account and allegiance information, including IP addresses; ban and unban accounts;
  mute and unmute characters; and message or disconnect online players. It cannot run other console
  commands, and passwords are never sent.
- Allow actions on the Players tab is a safeguard in ACEhole against mistakes. It does not limit what
  a connected program can ask the mod to do.
- One connection at a time. A message over 4096 bytes closes the connection.

QUICK START
===========

1. Open View → Settings → Server Settings and verify:
   - ACE Executable — path to ACE.Server.exe (default: C:\ACE\ACE.Server.exe)
   - Log File Path — path to ACE log file (default: C:\ACE\Logs\FULL\ACE_Log.txt)
2. Click ▶ Start Server.
3. The console tab shows all server output. The status bar updates with process metrics.

ACEhole connects to the mod only on a server it started itself.

CONFIGURATION — SETTINGS DIALOG
===============================

Server Settings tab (Paths / Cycles sub-tabs):

Setting                Default                       Description
---------------------  ----------------------------  -------------------------------------
ACE Executable         C:\ACE\ACE.Server.exe         Full path to ACE.Server.exe
Log File Path          C:\ACE\Logs\FULL\ACE_Log.txt  ACE server log file to tail
Auto-restart on crash  On                            Restart after unexpected process exit
Restart delay (sec)    5                             Wait time before auto-restart

One further setting is in data/config.json only: StopTimeoutSecs (default 180, minimum 30),
how long Stop and Restart wait for the server to exit before force-killing it.

UI Settings tab (General / Windows sub-tabs):
- General: Theme (Light / Dark / System), time format, minimize to tray, auto-refresh Server
  Status interval, suppress repeated console lines, Export/Import Config
- Windows: per-window always-on-top and show-in-taskbar toggles + remembered position for Main
  Window, Log Viewer, and Settings dialog

Logs tab (Log Files / Log Colors sub-tabs):
- Log Files: Max log file size, files to retain, debug logging, auto-delete
- Log Colors: color swatch buttons for each console and app log line type

REQUIREMENTS
============

- Operating System: Windows 10 or higher
- Framework: .NET 10.0 Runtime
- ACE Server: ACE.Server.exe with a valid configuration

BUILDING FROM SOURCE
====================

Prerequisites
-------------

- Visual Studio 2026 or later
- .NET 10.0 SDK
- For ACEholeMod only: an ACE server folder containing ACE.Server.dll

Build Steps
-----------

1. Open ACEhole.sln in Visual Studio
2. Build the solution:
       msbuild ACEhole.sln /p:Configuration=Release
3. Compiled executable: bin\Release\net10.0-windows10.0.17763.0\ACEhole.exe
4. Compiled mod: source\ACEholeMod\bin\Release\

The solution builds ACEhole and ACEholeMod together. The mod looks for the ACE server in C:\ACE;
to use another folder, see source/ACEholeMod (source/ACEholeMod/README.md). Without an ACE server
the mod reports an error, and ACEhole still builds.

DIRECTORY STRUCTURE
===================

    ACEhole/
    ├── data/                           # Settings, mod backups, profiles and reviews
    │   ├── config.json                 # Application configuration
    │   ├── backups.json                # Backup jobs and backup settings
    │   ├── restarts.json               # Scheduled restarts
    │   └── configbackups/              # Earlier copies of the server's Config.js
    ├── logs/
    │   ├── App/                        # Global app log (always active)
    │   │   └── AppLog_YYYY-MM-DD.log
    │   ├── Console/                    # Per-session server console log
    │   │   └── ConsoleLog_YYYY-MM-DD.log
    │   ├── Backups/
    │   │   └── Backups.log             # Backup activity
    │   └── ServerErrors/               # Error output from the server, one file for each run that wrote any
    ├── sounds/                         # Sound notification files
    │   ├── server_start.wav
    │   └── server_stop.wav
    └── docs/
        ├── README.txt                  # This file (plain text)
        └── ACEhole.html                # User guide (HTML)

AUTHOR
======

Ftuoil Xelrash

ACKNOWLEDGMENTS
===============

Built for ACE server administrators who want protection from accidental console closes and a
clean, supervised replacement for the batch-file restart loop.

---

Note: ACEhole requires a locally-installed ACE Dedicated Server. It is intended for server
owners/administrators running the server on the same machine as the application.
