# Zaper 3.8.7

Removed the FACEIT/server diagnostics window, region and account probes, dedicated game UDP presets, server IP lists and special exclusions. Standard game TCP/UDP processing, Discord, web strategies, application exclusions, auto-tuning, proxy upload limiting, diagnostics and tray preferences remain available.

The installer rebuilds the active configuration from the existing base and retained settings. Old profiles and history entries are migrated without restoring the removed preset. Obsolete feature assets and legacy helper scripts are removed from the installation. Previous configuration is backed up as `config.before-3.8.7.txt`.

Validation on Windows: 53 self-checks, 13 convenience checks, 11 UX checks, UI/tray/layout regression, clean isolated installation and upgrade from legacy settings, followed by 53 installed-package checks. The upgrade retains game/IPSet mode, strategy, fake selections, startup preferences and application exclusions. All passed. Local Python network tests (5) and release tooling tests (6) passed; Linux sources compile, but full Linux GUI/systemd execution was not performed on this Windows PC.

These checks do not establish live Discord voice/screen sharing or provider-specific bypass performance.
