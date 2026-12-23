# SchnitzelMagicLauncher – Windows

Windows x64, .NET 10 LTS / Avalonia 11.3.8. Build: BUILD.cmd (requires .NET 10 SDK). Self-contained EXE; transitive NuGet audit during build. See SECURITY-UPDATE-1.md for the Windows security update.

The launcher detects installed versions, manages a configurable download queue, stores release-specific partial and completed downloads, and supports multiple installer components. Registration or license-required packages use the official website. Settings and saved downloads remain compatible.

Installer starts automatically only from a new local staging folder, with Windows internet-zone marking, validated bytes and a valid Windows Authenticode signature from the expected Blackmagic publisher, and if no known Blackmagic UI process is running. Removable storage without alternate streams remains usable for downloads; the staged payload must support the mark. Direct uninstall uses only independently verified machine-context MSI registration. Other uninstall methods open Windows Apps after confirmation; registry strings are never executed. ZIP paths are validated and stages are unique. The source bytes and local stage are checked, and staged files are held against ordinary writes/deletion through installer exit. The launcher checks installed versions after installation and never forces a reboot. Keep/delete preferences remain unchanged.

Verification: GitHub Actions publishes Windows x64 and runs regression self-tests. Those tests are not a live Blackmagic install, a physical removable-drive test or a penetration test. See the acceptance checklist in SECURITY-UPDATE-1.md.
