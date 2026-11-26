# Changelog

All notable changes to EPS-RESETTER are documented in this file.

## [1.0.0] - 2026-11-17

### Added
- Initial release of EPS-RESETTER
- Printer discovery via Windows print subsystem (WMI)
- Model identification from printer/driver names
- Search and filtering (name, model, driver, IP, connection type, Epson-only)
- Printer detail page with driver, port, IP, spooler condition, location
- Web Admin address detection and validation (http/https)
- Diagnostics: spooler, driver, port, ICMP, TCP 9100, Web Admin checks
- Maintenance: Windows print queue, printer properties, test page, Web Admin
- Waste ink counter model compatibility registry (all models unsupported by default)
- Reset eligibility checks with safety policy
- Activity history (SQLite-backed)
- Settings: Web Admin scheme/ports, network timeout, display defaults
- Automatic status refresh every 45 seconds
- Command-line: --version, --scan, --ui-smoke
- 145 unit tests across 14 test files
- Login page with admin authentication
- Admin user management (CRUD)
- Gradient red/white theme throughout UI

### Safety
- No reset executor, service utility, activation key, or undocumented command
- No counter values are read (no vendor-authorised reader module included)
- No administrator credentials stored or requested
- TLS certificate validation never disabled
- All models default to "Unsupported" in compatibility registry
