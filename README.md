# codex-tray

A native Windows tray monitor for your Codex subscription limits: **5-hour** and **weekly**.

Click the tray icon for the same compact vertical bars and reset times as claude-tray.
Choose whether the icon percentage and colour follow the 5-hour limit, weekly limit, or whichever
is highest. Threshold, limit-reached and reset notifications are configurable per limit.

## Install

Download the installer or portable x64/ARM64 zip from
[Releases](https://github.com/awkto/codex-tray/releases/latest).
The installer is per-user, requires no administrator access, and can start the app with Windows.
Keep the portable package's `tools` folder beside the executable.
Windows binaries are currently unsigned.

## Connect

On first startup, choose **Sign in with ChatGPT** or select a detected Windows/WSL account and click
**Connect selected account**. You can rescan, or change accounts later through the tray menu.

Discovery checks the native Codex home (including a custom `CODEX_HOME`), every WSL distribution's
default user, and other users with `~/.codex/auth.json` under its home directories.
WSL connections run Codex inside the selected distribution/user, including common npm/nvm installations.
The distribution needs its own Codex CLI installation. Browser sign-in uses the bundled Windows
helper and works without a separate Windows Codex install.

This app connects to the existing authentication source rather than copying rotating tokens.
Codex handles sign-in and refresh. Disconnecting the monitor leaves the CLI signed in.
A browser sign-in is stored separately under `%APPDATA%\codex-tray\codex`.
Settings, startup entries, installer identity and update checks are separate from claude-tray.

Only ChatGPT subscription accounts provide these windows; API-key accounts are not supported.
The app uses [Codex account RPCs](https://learn.chatgpt.com/docs/app-server) and never starts a model
turn. It polls every five minutes by default, retains stale results during temporary failures,
and backs off when rate limited. If no windows are returned, the flyout says so.

## Development and releases

Forked from [awkto/claude-tray](https://github.com/awkto/claude-tray) commit
`9b2daa5`, before Codex was added to that app. This first release targets Windows.

```sh
dotnet build src/CodexTray/CodexTray.csproj -c Release
dotnet run --project tests/CodexTray.Tests -c Release
```

.NET 8 WPF, H.NotifyIcon and Windows toast notifications. Linux can cross-build the Windows app.
The test harness runs on Linux and Windows and tests quota parsing and the account RPC transport.
For local Windows browser sign-in, put the official Codex executable at `tools/codex.exe` beside
the build output, or make `codex.exe` available on PATH.

Main/PR CI builds and tests. Push a semver tag (`v0.1.0`, etc.) after main CI passes:
Release CI publishes self-contained x64/ARM64 portable zips, an x64 installer and SHA256 checksums.
It bundles Codex 0.153.4 with pinned SHA256 hashes and its Apache-2.0 notices.
MinVer derives the app version from this repository's own tags.

Track work at [GitLab](https://gitlab.dnsif.ca/github/codex-tray).
The app is MIT licensed; bundled Codex is Apache-2.0. This is an independent application.
