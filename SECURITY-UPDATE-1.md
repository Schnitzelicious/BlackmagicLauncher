# Windows security update 1 – Arbeitsauftrag und Abnahme

Basis: Windows 0.5.8.1; Prüfbericht vom 15.12.2026 (0.5.6), Befunde 2, 9, 10 und 11. Ziel: 0.5.8.2, ausschließlich Branch windows. Keine macOS-, master-, UI-Redesign-, Katalog-, Versionserkennungs- oder Feature-Erweiterungen. Keine Migration/Löschung vorhandener Downloads oder Einstellungen. Die Maßnahmen von Update 2 und 3 sind nicht Teil dieses Auftrags.

## Arbeitsauftrag an den Entwickler

Handle als Security Engineer und C#-Entwickler. Prüfe den aktuellen Quellcode, die Build-Konfiguration, den Datenfluss sowie die Grenzen des Betriebssystems, bevor du änderst. Nutze minimal erforderliche Rechte, sichere Defaults und eindeutige Fehlerpfade. Keine automatischen Adminrechte, kein Abschalten von Defender, UAC, SmartScreen, Signatur-, Zertifikats- oder TLS-Prüfungen. Keine Umgehung von Registrierung/Lizenzbedingungen. Keine Passwörter, Zugriffstoken oder personenbezogenen Daten in Protokollen. Bestehende HTTPS-Allowlist, Redirect-, ZIP- und SHA256-Prüfungen erhalten.

1. .NET 10 LTS: Projekt, lokaler Single-EXE-Build und Windows-Workflow konsistent aktualisieren. Self-contained x64 und ungetrimmter Build bleiben erhalten. Direkte und transitive NuGet-Abhängigkeiten auditieren. Bekannte hohe/kritische Advisories und nicht verfügbare Auditdaten dürfen nicht stillschweigend ignoriert werden. Kein ungeprüfter Framework-/UI-Majorwechsel. Patch-Version erhöhen.
2. Deinstallation: Registry nur als Erkennungsquelle behandeln. Nie Registry-Befehle, Pfade oder Argumente direkt ausführen. Nur eindeutig bestätigte systemweit installierte MSI-Produkte mit gültiger GUID, echtem Windows-Installer-Produktstatus, Produktidentität und erwartetem Hersteller dürfen über die feste System-msiexec.exe /x GUID /norestart ausgeführt werden. Nach Nutzerbestätigung erneut prüfen. Kein unbemerkter Reboot. Bei fehlender, manipulierter, mehrdeutiger, per-user oder nicht-MSI Registrierung nur nach ausdrücklichem Klick die Windows-App-Einstellungen öffnen. Keine Deinstallation als Administrator erzwingen. Laufende Installationen, Downloads, Abbruch, Schließen, Neustartcodes und nachgelagerte Erkennung berücksichtigen.
3. Herkunftskennzeichnung: Vollständige Windows-Downloads und wiederverwendete Dateien auf Dateisystemen mit Named Streams mit Internet-Zone 3 markieren; strengere Markierungen nicht absenken. Keine Tokens/Download-URLs in ADS. Teil-Downloads nie starten. ZIP-Inhalte einschließlich des tatsächlich gestarteten EXE-/MSI-Payloads markieren. NTFS, FAT/exFAT, schreibgeschützte und getrennte Laufwerke, fehlende Berechtigungen und unbekannte Dateisysteme berücksichtigen. Keine direkte Ausführung aus einem externen/ungesicherten Speicherort; falls lokales sicheres Staging nicht möglich ist, klar abbrechen. Windows-Mechanismen ergänzen, nicht behaupten, dass Mark of the Web einen bestimmten SmartScreen-Dialog erzwingt.
4. Signatur/Dateiaustausch: Vor Start exakt die verwaltete Version mit SHA256/Größe anhand eines geöffneten, gegen Schreiben/Löschen geschützten Handles prüfen. Aus exakt diesen Bytes in einen frischen lokalen Arbeitsordner kopieren/entpacken. Keine Reparse Points oder unsicheren ZIP-Pfade; keine alten/externalen Arbeitsordner ausführen. Kopierte Bytes erneut prüfen, Dateien und Verzeichnisse sperren, unerwartete Inhalte ablehnen, strengere Zone beachten. Authenticode muss gültig sein und der erwartete Blackmagic-Herausgeber bestätigt werden. Signaturfehler, Timeout, beschädigte/manipulierte Datei, fehlender Speicher, Abbruch, laufende Blackmagic-Software und gesperrte Datei => kein automatischer Start. Sperren bis zum Ende des gestarteten Installers halten, danach freigeben. Kein stiller Fallback auf unsichere Ausführung. Installer-Dialoge und bestehende Nutzerpräferenzen erhalten. Nicht gestartete eigene Stages nach Möglichkeit sicher entfernen; niemals fremde Dateien löschen.
5. Tests/Release: Isolierter Security-Branch, ein Windows-Build auf GitHub-Runner, keine Änderung an macOS. Nur bei erfolgreichem Build und bestehenden/neuen Regressionstests integrieren; keine ungetestete Veröffentlichung als latest. CI muss tatsächlich den Security-Testabschluss nachweisen. Berichte konkrete Testresultate, nicht getestete Fälle und Restrisiken. Keine Behauptung, dass lokaler Angreifer mit gleicher Benutzeridentität vollständig ausgeschlossen ist.

## Akzeptanzfälle

| Fall | Sollverhalten |
| --- | --- |
| .NET 10 Windows-x64 Single-EXE | Build und bisherige Self-Tests erfolgreich, direkte/transitive Auditdaten ausgewertet |
| Fremder/manipulierter MSI-ProductCode, fremder Hersteller, per-user/Multi-Kontext, advertised/unbekannt | Kein Launcher-gesteuerter Deinstaller |
| Gültiges systemweites Blackmagic-MSI | Nur feste System-msiexec-Argumente nach Nutzerbestätigung; anschließend Status neu prüfen |
| EXE-Deinstaller oder unklare Registrierung | Windows-App-Einstellungen nur nach ausdrücklichem Klick |
| Download mit ADS-Unterstützung | Internetzone beim Abschluss schreiben und nach Umbenennen erhalten |
| Bereits vorhandene restriktive Zone | Nicht auf Zone 3 absenken; automatischer Start gesperrt |
| FAT/exFAT, USB oder read-only Cache | Downloadbibliothek intakt, lokal markierter und verifizierter Stage für Auto-Start |
| Beschädigte/ausgetauschte Datei, Pfadmanipulation, bösartiges ZIP | Vor Prozessstart blockieren |
| Gesperrte/fehlende Datei, fehlender Speicher, Signaturprüfung fehlgeschlagen | Sichtbare sichere Fehlermeldung; vorhandener Download nicht pauschal gelöscht |
| Unsigned/falscher Publisher | Kein Prozessstart |
| Gültiger Publisher, mehrere ZIP-Komponenten | Auswahl beibehalten, nur ausgewählten erwarteten Installer öffnen, Payloads bis Ende gesperrt |
| Laufende Blackmagic-Software / Launcher schließt / UAC abgebrochen | Kein erzwungener Start, kein Kill fremder Prozesse, keine vorgetäuschte erfolgreiche Installation |
| Bestehender Cache, Pause/Fortsetzen, FORCE, parallele Downloads, Keep/Delete | Keine Regression, keine Änderung des Bibliothekslayouts oder Preferences |
| Windows-Release | Nur aus windows nach erfolgreichem Build; Mac-Asset bleibt unverändert |

## Testumfang

Automatisierbar: bestehende Self-Tests, MSI-Policy mit kontrollierten Rückgaben und realem unbekanntem ProductCode, NTFS-ADS/Lese-/Schreib-/Löschsperren, ungültige Signatur, Hash-Abweichung, ZIP-Pfadprüfung. Ein Windows-CI-Runner ist kein Ersatz für reale Installation/Deinstallation von Blackmagic-Produkten. Live-Tests mit Herstellerpaketen, verschiedenen Datenträgern, UAC, Windows 10/11 und Installer-Verhalten (z.B. versucht ein Installer seine eigenen gesperrten Dateien zu verändern?) vor breiter Verteilung auf einem separaten Testrechner nachholen. Eine lokale Schadsoftware mit denselben Benutzer-/Adminrechten ist keine vollständig isolierte Sicherheitsgrenze.

## Offizielle Spezifikationen

- https://dotnet.microsoft.com/en-us/platform/support/policy
- https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages
- https://learn.microsoft.com/en-us/windows/win32/api/msi/nf-msi-msigetproductinfoexw
- https://learn.microsoft.com/en-us/windows/win32/fileio/using-streams
- https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getvolumeinformationw

Audit finding during isolated build: Tmds.DBus.Protocol 0.21.2 (transitive Avalonia dependency) failed NU1903, CVE-2026-39959 / GHSA-xrw6-gwf8-vvr9. Pin the upstream backported security fix 0.21.3 instead of suppressing the advisory or switching unrelated major UI versions. The D-Bus attack surface is primarily relevant to Unix desktop integration; audit the dependency regardless of platform.
