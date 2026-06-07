# Arris TG3442S Endpoint Notes

Discovery was performed against `http://192.168.0.1` with the Web UI's encrypted login flow. Reboot, reset, Wi-Fi configuration, WAN configuration, firmware, restore, and other mutating actions were not executed.

## Authentication

- `GET /` redirects to `/custom/1/landing.php`.
- `GET /custom/1/landing.php` redirects to `/login.php` when unauthenticated.
- `GET /login.php` returns the login form and client-side SJCL parameters `salt` and `iv`.
- `PUT /actionHandler/ajaxSet_login.php` accepts encrypted JSON login data.
- `PUT /actionHandler/ajaxSet_SessionActive.php` can take over an already active Web UI session. The exporter only does this when `--allow-session-takeover true` or `MODEM_EXPORTER_ALLOW_SESSION_TAKEOVER=true` is set.
- `PUT /actionHandler/ajaxSet_logout.php` exists but is not required by the exporter.

## Read-Only Endpoints Used By Exporter

| Endpoint | Auth | Data | Exporter use |
| --- | --- | --- | --- |
| `GET /actionHandler/ajax_userbar.php` | No/Session | JSON userbar state: battery, Internet, Ethernet, Wi-Fi, MoCA, firewall | Connectivity and enabled-device gauges |
| `GET /wan.php` | Session | WAN state, uptime, DOCSIS initialization, cable modem metadata, downstream/upstream QAM and OFDM/OFDMA tables, codewords | DOCSIS signal, lock, uptime, codeword metrics |
| `GET /hardware.php` | Session | Model, vendor, hardware revision, memory, flash, serial | Hardware info and memory metrics; serial is intentionally not exported |
| `GET /software.php` | Session | Software image, firmware, PacketCable, RDK, SDK, Wi-Fi driver | Software info metric |
| `GET /connection_status.php` | Session | WAN, LAN, IPv4/IPv6, Wi-Fi status | Documented as useful fallback; not required for current metrics |

## Additional Discovered Pages

These pages were linked from the authenticated UI. They were not needed for the initial exporter metric set.

- `/at_a_glance.php`
- `/battery.php` (returned 403 in bridge-mode discovery)
- `/connected_devices.php`
- `/device_discovery.php`
- `/docsis_rf_spectrum_analyzer.php`
- `/dynamic_dns.php`
- `/firewall_settings_ipv4.php`
- `/lan.php`
- `/moca.php`
- `/network_diagnostic_tools.php`
- `/remote_management.php`
- `/software.php`
- `/time.php`
- `/troubleshooting_logs.php`
- `/wan.php`
- `/wan_configuration.php` (linked edit page; not used)
- `/wifi_mesh_settings.php`
- `/wireless_network_configuration.php`
- `/wireless_network_configuration_edit.php`

## Forbidden Or Mutating Endpoints

Do not call these from the exporter:

- `PUT /actionHandler/ajaxSet_Reset_Restore.php`
- reboot, reset, restore, firmware update, apply/save forms
- Wi-Fi, WAN, LAN, firewall, DHCP, dynamic DNS, remote management, password, or account management setters
- diagnostic actions that start scans or line tests unless a user explicitly asks for them outside the exporter
- `wan_configuration.php` and other edit/configuration pages

## Relevant Live Page Structure

`/wan.php` contained the most useful modem monitoring data. The visible tables have empty `<tbody>` elements; the actual values are embedded in a JavaScript `channelData` object and then rendered client-side.

- Downstream QAM: `Index`, `Frequency (MHz)`, `Power Level (dBmV)`, `SNR (dB)`, `Modulation`, `Lock Status`
- Downstream OFDM: `Index`, subcarrier range, `Avg RxMER ... (dB)`, `Power Level (dBmV)`, `Modulation`, `Lock Status`
- Upstream QAM: `Index`, `Frequency (MHz)`, `Power Level (dBmV)`, `Channel Type`, `Symbol Rate (KSym/sec)`, `Modulation`, `Lock Status`
- Upstream OFDMA: subcarrier range, `Symbol Rate (KSym/sec)`, `Power Level (dBmV)`, `Lock Status`, `Modulation`
- CM Error Codewords: `Unerrored Codewords`, `Correctable Codewords`, `Uncorrectable Codewords`

Additional read-only AJAX endpoints discovered on other pages but not used by the exporter:

- `GET /actionHandler/ajax_troubleshooting_logs.php`
- `GET /actionHandler/ajax_docsis_spectrum_analyzer.php`

Both are left out of the default exporter because logs and spectrum scans are not needed for baseline Prometheus metrics.
