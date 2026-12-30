# Feature Modules Directory

Built-in independent feature modules shipped with ISLAND:

- **Clipboard** (`clipboard`): Event-driven `WM_CLIPBOARDUPDATE` listener, text/image previews, pinning, search, sensitive-format exclusion, and opt-in SQLite persistence.
- **Weather** (`weather`): Keyless Open-Meteo geocoding + hourly/7-day forecasts, 15-minute local caching, offline fallback, °C/°F toggle, and opt-in device geolocation.
- **SystemMonitor** (`system-monitor`): Low-overhead Win32 CPU/RAM/disk/battery/network/uptime monitoring with adaptive polling backoff and optional LibreHardwareMonitor GPU/temp sensors.
- **QuickActions** (`quick-actions`): Core Audio master volume/mute, WMI/DDC brightness, GDI PNG screenshot capture, app/folder/Windows Settings launchers, and `SendInput` shortcuts.
- **Notifications** (`notifications`): Deduplicating notification feed service + Windows `UserNotificationListener` integration with event-driven updates and clean fallbacks.

See [../../docs/MODULE_DEVELOPMENT.md](../../docs/MODULE_DEVELOPMENT.md) to build your own module.
