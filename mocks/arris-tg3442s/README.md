# Arris TG3442S Mock

Sanitized fixtures for the read-only endpoints used by the exporter.

Mapped paths:

- `/login.php` -> `login.php.html`
- `/actionHandler/ajax_userbar.php` -> `actionHandler/ajax_userbar.php.json`
- `/wan.php` -> `wan.php.html`
- `/hardware.php` -> `hardware.php.html`
- `/software.php` -> `software.php.html`
- `/connection_status.php` -> `connection_status.php.html`

The fixtures intentionally use documentation IP ranges, fake MAC addresses, and sanitized serial/software values.
