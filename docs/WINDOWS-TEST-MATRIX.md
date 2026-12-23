# Windows release validation

Automated tests cover actual image/PDF/ZIP output, cancellation/retry isolation, input activation state, settings, remembered activity, IPC and installer path validation. They cannot establish native drag reliability across Windows configurations.

Before calling a release production-ready, record OS build, display arrangement, scale, source application and result for each case below. Use synthetic files. A blank check means unverified.

| Scenario | Windows 10 x64 | Windows 11 x64 |
| --- | --- | --- |
| Clean non-admin EXE installation and launch | [ ] | [ ] |
| Upgrade with preferences retained | [ ] | [ ] |
| Upgrade refuses to interrupt an active conversion | [ ] | [ ] |
| Uninstall removes application entries and preserves originals/results | [ ] | [ ] |
| Explorer drag, then each assigned modifier | [ ] | [ ] |
| Modifier without dragging leaves Explorer uninterrupted | [ ] | [ ] |
| Release modifier, hover, drop; Escape cancellation | [ ] | [ ] |
| Click away without prior activation; destination receives its click | [ ] | [ ] |
| Click-away with shortcuts disabled; modal dialogs stay protected | [ ] | [ ] |
| Outside drag release dismisses; inside drop/header dragging stays usable | [ ] | [ ] |
| FileDrop from another non-elevated source; unsupported payload | [ ] | [ ] |
| Multi-image selection creates one PDF in supplied order | [ ] | [ ] |
| Mixed selection creates one ZIP; duplicate names and empty folders survive | [ ] | [ ] |
| Draw, move and replace a free/preset crop; batch relative crop | [ ] | [ ] |
| Video compression, MP3 extraction, trim, speed, snapshot and cancellation | [ ] | [ ] |
| Excel/PowerPoint export with installed Office and without Office | [ ] | [ ] |
| 100%, 150%, 200% scaling and mixed-DPI monitors | [ ] | [ ] |
| Negative monitor coordinates and wheel near each edge | [ ] | [ ] |
| Explorer restart restores notification-area icon | [ ] | [ ] |
| Multiple context-menu launches relay a single selection | [ ] | [ ] |
| Narrator, keyboard-only UI, high contrast and reduced motion | [ ] | [ ] |
| Missing/locked/read-only/full output destination | [ ] | [ ] |
| Cancel one job while siblings continue; retry from Activity | [ ] | [ ] |
| Remembered interruption recovery after abrupt process termination | [ ] | [ ] |
| Networking disabled during image/PDF/ZIP work | [ ] | [ ] |

The hook recognizes pointer drag gestures and modifier transitions; it does not intercept other applications' `IDataObject`. Shell selection is a preview from the active Explorer window only. WPF/OLE obtains the authoritative local-file payload over the drop target. Elevated source applications, virtual/cloud-only shell items and application-specific payloads require separate testing and may need a fallback entry point.
