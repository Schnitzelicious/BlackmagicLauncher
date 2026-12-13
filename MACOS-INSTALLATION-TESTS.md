# macOS 0.5.7.3 regression checklist
- SmartView opened but not recognized; restart; download Multibridge and MultiView. Each completed archive must proceed to installer preparation independently of SmartView's pending verification.
- Resume old single-record pending-install.json and new multi-record journal. Ready items survive restart and may be explicitly opened, no surprise installer launch on startup.
- An opened DMG or Installer window is not proof of installation. Match actual app/receipt with requested version. Unconfirmed items remain independently actionable (check, open, stop tracking). Do not delete unconfirmed installers.
- After confirmed install apply remembered cleanup preference or show dialog, then restore notes; if DMG is mounted defer cleanup until ejected.
- Invalid archive, cancelled installer, unknown version, and legacy incompatible apps must not block other products or claim success.
- Existing downloaded ZIP and complete.json are normal: manifest stores release identity/size/hash, extracted DMG is in InstallerWork, only prepared once the launch queue reaches the product.
- No Windows/master changes. Real macOS UI, application recognition and actual installer outcomes require device testing.

CI executes --self-test on the published ARM64 binary: old and new journal serialization, launch gate, SmartView/MultiView aliases, and negative version checks. This is not a GUI or real installer test. Cleanup prompts are serialized independently of version scanning. Success notes return after three seconds even when cleanup dialog is open.
