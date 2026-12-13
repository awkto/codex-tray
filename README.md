# codex-tray

A tiny usage-limit monitor for Codex: a native **Windows** system-tray app and a **GNOME Shell**
extension for Ubuntu. It shows your ChatGPT subscription's **5-hour** and **weekly** Codex limits.

Sibling of [claude-tray](https://github.com/awkto/claude-tray), forked from it at commit `9b2daa5`.
Both can be installed side by side: settings, startup entries, extension UUID and update checks are
separate.

> **Unofficial.** This is a community project, not affiliated with or endorsed by OpenAI. It reads
> limits through the Codex CLI's experimental app-server, so it may break when Codex changes.

## What it does

- **Tray icon** that changes colour as you approach your limits (green → orange → red, grey when
  signed out or offline), with the percentage of the 5-hour limit, the weekly limit, or whichever
  is higher. On GNOME the icon stays white by default and the percentage carries the colour; turn
  off the monochrome icon in Preferences to tint it.
- **Notifications** when a limit crosses a configurable threshold (default **90%**), when it reaches
  100%, and optionally when it resets.
- **Compact flyout**: click the tray icon and a small popup appears next to the tray with two
  **vertical bars** (5-hour and weekly), each with a percentage and reset time.
- **Easy sign-in**: sign in with ChatGPT in the browser, or connect an existing Codex CLI login,
  including one inside **WSL**.
- **Start at login** and (on Windows) a daily check for new releases.

## Install

Everything installs from the files on the [latest release](https://github.com/awkto/codex-tray/releases/latest).

### Windows

Download `codex-tray-setup-<version>.exe` and run it: per-user install, no admin needed,
optional start-at-login. Portable zips (`win-x64` and `win-arm64`) are published alongside;
keep the portable package's `tools` folder beside the executable.

Binaries are not code-signed yet, so SmartScreen may warn on first run.

On first launch you'll get a connect window: **Sign in with ChatGPT** (browser), or pick a
detected Codex account and click **Connect selected account**. The app scans the native Codex home
(including a custom `CODEX_HOME`) *and every WSL distro's* home directories for `~/.codex/auth.json`.
A WSL account needs the Codex CLI installed inside that distro (npm and nvm installs are found);
browser sign-in uses the bundled Codex helper and needs no separate Windows install.
You can rescan or switch accounts later from the tray menu.

### Ubuntu / GNOME (24.04, 26.04, GNOME 45–50)

The Ubuntu version is a GNOME Shell extension: a colour-coded indicator in the top bar with a
popup showing the two usage bars, and desktop notifications at your alert threshold.
It asks your local Codex CLI for the limits, so install Codex and sign in with `codex login`
(ChatGPT account). Common native, npm and nvm installs are found automatically; Preferences
lets you set a custom executable or Codex home.

**Option A: `.deb` package** (system-wide):

```bash
VERSION=0.2.1   # the latest release
wget https://github.com/awkto/codex-tray/releases/download/v$VERSION/codex-tray_${VERSION}_all.deb
sudo apt install ./codex-tray_${VERSION}_all.deb
# Log out and back in once, then:
gnome-extensions enable codex-tray@awkto.github.io
```

If you previously installed the zip, run `gnome-extensions uninstall codex-tray@awkto.github.io`
first, otherwise the per-user copy shadows the system copy.

**Option B: extension zip** (current user only):

```bash
wget https://github.com/awkto/codex-tray/releases/latest/download/codex-tray@awkto.github.io.shell-extension.zip
gnome-extensions install --force codex-tray@awkto.github.io.shell-extension.zip
# Log out and back in (Wayland), then:
gnome-extensions enable codex-tray@awkto.github.io
```

Settings (limit shown in the panel, thresholds, poll interval, notifications, Codex paths) live
under `gnome-extensions prefs codex-tray@awkto.github.io`. After upgrading, log out and back in.

Checksums for all release files are in `SHA256SUMS.txt` and `linux-assets.sha256`.

## How it gets data

Both versions start `codex app-server` and call its `account/rateLimits/read` RPC (the CLI handles
sign-in and token refresh). Only the `codex` bucket is used; its primary and secondary windows
become the 5-hour and weekly bars (by window length, if the server ever swaps them). It never starts
a model turn, so polling costs no usage.

Polling defaults to every five minutes. Temporary failures keep the last result (marked stale),
rate limiting backs off, and opening the popup does not make an extra request. If the account
returns no windows, the popup says so rather than showing 0%.

Only ChatGPT subscription accounts have these limits; API-key logins are not supported.

## Privacy and credentials

- The app never reads or copies your tokens. Codex handles sign-in and token refresh; the monitor
  only receives the account type and email, limit percentages and reset times from `codex app-server`.
- Connecting an existing CLI login uses it in place, and disconnecting the monitor leaves the CLI
  signed in.
- On Windows, a browser sign-in made through the app is kept in its own Codex home under
  `%AppData%\codex-tray\codex`, separate from any CLI login. Settings live in
  `%AppData%\codex-tray\settings.json` (no secrets, but the connected account's label, which
  includes its email and WSL distro/user).
- Network traffic comes from the Codex CLI talking to OpenAI as it normally does and, on Windows
  once a day, the GitHub Releases API to check for a new version.

## Building from source

Windows app:

```
dotnet build src/CodexTray/CodexTray.csproj -c Release
dotnet run --project tests/CodexTray.Tests -c Release
```

Requires the .NET 8 SDK. Cross-compiling from Linux works (`EnableWindowsTargeting` is set), and
the test harness runs on Linux. For browser sign-in in a local build, put the official
`codex.exe` at `tools/codex.exe` beside the build output, or have it on PATH; release builds
bundle a pinned Codex with its Apache-2.0 notices.

GNOME extension:

```bash
node tests/gnome-limits.mjs          # quota parsing and notification logic
bash tools/pack-gnome.sh             # extension zip
bash tools/pack-deb.sh <version>     # .deb
gjs -m tests/gnome-live.js           # optional: live check against your Codex login
```

Tech stack: .NET 8 / C# / WPF with `H.NotifyIcon.Wpf` on Windows, Inno Setup installer; GJS for the
GNOME extension. GitHub Actions builds and tests on push/PR and publishes a release on semver tags
(`v1.2.3`). See [docs/DESIGN.md](docs/DESIGN.md) for design notes.

## License

MIT. The bundled Codex CLI is Apache-2.0.

The tray and app icons use the ChatGPT logo (via [UXWing](https://uxwing.com/chatgpt-icon/)) only to
identify the product this app monitors. ChatGPT, Codex and OpenAI are trademarks of OpenAI; this
project is not affiliated with or endorsed by OpenAI. The MIT licence does not cover the logo.
