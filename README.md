# codex-tray

A Windows tray app and GNOME Shell extension for your Codex subscription limits: **5-hour** and **weekly**.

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
`9b2daa5`, before Codex was added to that app.

## GNOME / Ubuntu

GNOME Shell 45–50 (including Ubuntu 24.04 and 26.04). Install Codex CLI and sign in
with ChatGPT using `codex login`. The extension discovers common native/npm/nvm
installations; Preferences supports custom executable and Codex home paths.

Install through the existing awkto APT repository:

```sh
curl -fsSL https://gist.githubusercontent.com/awkto/7630588151f0a5c52c32efdff693d98e/raw/add-awkto-apt.sh | bash -s -- codex-tray
# Log out and back in, then:
gnome-extensions enable codex-tray@awkto.github.io
```

Or install the Debian package from Releases:

```sh
sudo apt install ./codex-tray_0.2.0_all.deb
# Log out and back in, then enable as your desktop user:
gnome-extensions enable codex-tray@awkto.github.io
gnome-extensions prefs codex-tray@awkto.github.io
```

Or install the release ZIP for your user:

```sh
gnome-extensions install --force codex-tray@awkto.github.io.shell-extension.zip
# Log out and back in, then enable as above.
```

When switching from ZIP to APT, uninstall the per-user copy first so it cannot
shadow the system extension. After APT upgrades, log out and back in.

The panel icon and percentage follow the selected 5-hour, weekly, or worst limit.
The popup shows both vertical bars, reset times, stale/error messages, Refresh,
sign-in help and Preferences. Alerts cover thresholds, 100%, and optional resets.
Polling defaults to five minutes; rate limits cause backoff. Opening the popup
does not make an extra network request. The extension never starts a model turn.

Linux release CI builds an extension ZIP and an architecture-independent Debian
package with SHA256 checksums. Test and package locally:

```sh
node tests/gnome-limits.mjs
bash tools/pack-gnome.sh
bash tools/pack-deb.sh 0.2.0
# Optional authenticated GJS integration test:
gjs -m tests/gnome-live.js
```

## Windows development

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
