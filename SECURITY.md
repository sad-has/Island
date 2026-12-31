# Security Policy

## Supported Versions

| Version | Supported          |
| ------- | ------------------ |
| 1.0.x   | Supported          |
| < 1.0   | Pre-release (upgrade to 1.0.x) |

## Security & Privacy Model

ISLAND runs as a standard-user desktop utility and is designed around strict privacy boundaries:

- **Zero Telemetry**: ISLAND collects no usage analytics or crash telemetry.
- **Clipboard Isolation**: Clipboard history is stored in memory only by default, never transmitted over the network, ignores sensitive exclusion formats (`ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`), and persists locally to SQLite (`%LocalAppData%\ISLAND\clipboard.db`) only when explicitly opted in by the user.
- **Weather Network Scope**: Queries only Open-Meteo geocoding/forecast endpoints over HTTPS, using explicit manual coordinates unless automatic device geolocation is explicitly opted in.
- **Verified Software Updates**: Checking for updates runs only on explicit user click (**About & Credits → Check for Updates**), permits downloads strictly from HTTPS GitHub hosts, validates archive paths against Zip-Slip traversal, and verifies downloaded ZIPs against `checksums.txt` SHA-256 hashes before staging an update.
- **Custom Shortcut Execution**: Shortcut commands launch strictly user-configured applications, folders, Windows Settings URIs (`ms-settings:`), or key chords. Community JSON themes (`ThemeDefinition`) are parsed strictly as data (colors/metadata) with zero executable code.
- **Non-Elevated Execution**: All core features, global hotkeys (`RegisterHotKey`), and Windows startup registration (`HKCU\...\Run`) operate under standard user privileges.

## Reporting a Vulnerability

If you discover a potential security or privacy vulnerability in ISLAND:

1. **Do not** disclose the issue in a public GitHub issue or pull request before maintainers have investigated.
2. Submit a private report via GitHub's **Security Advisories** ("Report a vulnerability" under the repository's **Security** tab) with reproduction steps, affected version, and potential impact.
3. Maintainers aim to acknowledge reports within 72 hours and coordinate a fix before public disclosure.
