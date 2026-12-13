# codex-tray design

Fork of claude-tray at 9b2daa5, before mixed-provider support.

GNOME uses the local CLI via asynchronous Gio subprocess JSONL IO, with a bounded
timeout, cancellation on disable/account change, and process cleanup. It shares
pure quota/notification logic with Node tests. A GJS live integration check exercises
the exact transport. Only Codex primary/secondary windows are rendered. Settings,
UUID, schema and CSS are isolated from the Claude extension.

Linux release CI attaches the extension ZIP and Architecture: all Debian package.
A host-side publish script (kept outside this repo) downloads and checksum-validates the Debian release,
then invokes the existing signed APT index generator without changing its repository.

Account discovery validates each source through Codex app-server account/read. Native sources
use the bundled executable and the selected CODEX_HOME. WSL sources use wsl.exe with explicit
distribution/user arguments and a fixed login-shell command, keeping paths/usernames out of
shell interpolation. No token contents enter the monitor.

Browser sign-in launches a separate native app-server with an app-specific home, starts the
managed ChatGPT login, opens the returned HTTPS URL and awaits the matching completion event.
Cancelling or closing kills the helper session. Existing CLI sources are connected without
copying tokens or logging out the CLI.

UsageClient opens a bounded app-server session and requests account/rateLimits/read.
UsageSnapshot selects only the codex bucket, accepting both the current map and legacy response.
Primary and secondary windows become 5-hour and weekly limits. Durations take precedence if
the server reverses window order. Unavailable data remains unavailable, not zero usage.

UsagePoller serializes polling and discards results after an account switch. Temporary failures
retain the last snapshot; authentication failures clear it. Rate limiting applies exponential
backoff to manual and timer requests. Notifications and icon severity use the same two windows.

Installer GUID, mutex, registry startup key, config directory, binary name and update URL
are unique to codex-tray. The original mascot is replaced by the ChatGPT knot glyph (UXWing brand icon).

Verification includes cross-platform protocol tests with a fake subprocess, quota fixtures,
Windows WPF compilation and semver release packaging. Interactive Windows/WSL onboarding must
also be checked on a real Windows desktop; cross-compilation cannot validate that interaction.
