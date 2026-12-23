# Repair audit — 2026-10-19

This is a historical repair log. Earlier incomplete-feature lists describe those earlier builds; current capabilities and limitations are in README.

| Finding | Repair |
| --- | --- |
| Launcher used nonexistent TangerineWin.exe instead of AssemblyName Tangerine | Correct filename, visible build errors, published-folder support |
| Independent installed and source processes were running | Distinguish installed shortcuts from workspace builds; update through installer |
| Release process locked assemblies, causing MSB3021/MSB3027 | Exit running copy before replacing files |
| Tray reads disk icon but project only embedded it | Copy icon to output/publish and check icon creation |
| WebP/AVIF/ICO targets fell through to PNG encoder | Reject unsupported targets and filter wheel |
| Tools wrote PNG under BMP/GIF/TIFF extensions | Use matching encoders, test output signatures |
| UI showed DONE even for failed conversion jobs | Return actual queue jobs, count outcomes, retain error panel |
| Shift alone triggered inside Explorer | Require held mouse button and movement |
| Hook callback activated overlay and read unrelated Explorer selection | Dispatch asynchronously, avoid activation, use real OLE FileDrop data |
| Escape only reset labels | Hide overlay |
| Waiting queue slots escaped cancellation handler | Catch semaphore wait cancellation; release only acquired slots |
| Copy/Share actions had no handler | Implement clipboard copy, remove unimplemented sharing |
| Folder was inserted into PowerShell code | Use process WorkingDirectory |
| Installer ignored publish failure, forced startup | Check exit code, make startup registration optional |
| Installer used wildcard-aware registry paths containing a literal star | Use Registry.CurrentUser methods to register/remove the exact file context-menu key |

Baseline: 24 tests passed despite the above problems. After repairs: 30 tests pass, including JPEG/BMP/GIF/TIFF signatures, unsupported-output rejection, queue failure and cancellation. Existing tests cover image-to-PDF header and ZIP round-trip. Automated tests do not validate Explorer gestures.

Still incomplete: production EXE/MSIX installer, bundled runtime, full conversion matrix, document/PDF processing engines, editing previews, codec-specific FFmpeg verification, single-instance IPC, configurable hotkeys, mixed-monitor DPI placement. The global Explorer gesture, desktop drags, shelf and shell integration require broader manual validation. No production-complete claim is made.

Reference: https://tangerineformac.com/

Windows OLE drop target: https://learn.microsoft.com/en-us/windows/win32/api/oleidl/nn-oleidl-idroptarget

## Version 1.1 functional update

Image processing now uses Magick.NET with real WebP/AVIF encoding and HEIC decoding. HEIC editing produces a PNG copy. PDF processing uses PDFsharp, PDFtoImage/PDFium and PdfPig. Multiple images → one multipage PDF is handled as one queue job. PDF merge/split/rotate/reverse/page-selection/metadata/image compression and all-page PNG/JPG/text export are implemented. The result panel includes Open result. The win-x64 package includes .NET and native backends. See README for remaining limitations.

62 automated tests passed before the last UI-only verification, including rendering the resulting PDFs with the native backend. A two-image operation was also executed through the installed wheel and independently checked by Poppler: one PDF, two pages, correct orientation/order. No claim is made that the entire original specification is complete.

Final verification: 63 tests passed. Installed version 1.1.0 matches the published core assembly. Both PDF conversion and PDF tools menus were visually inspected in the installed executable; Split produced two separate one-page PDFs from the sample two-page document. The process remains running for normal tray use.

## Version 1.2 — UI and workflow overhaul

Shared dark/light/system themes, original vector icons, clearer six-action radial pages, selection thumbnails, keyboard interaction, pointer-movement guard and monitor-aware overlay placement. The shelf now has thumbnails, per-item removal and an always-on-top toggle. Results include size, open/reveal actions and readable failure details.

Added image-editing previews with dimensions/aspect lock, crop presets and compression quality. Compression preserves dimensions and uses WebP for formats without a useful quality-controlled output. Added PDF page thumbnails, include/exclude controls and reorder buttons. Output-folder preferences and configurable drag keys now control execution; preferences are written atomically and save failures are shown. Context-menu preferences persist. Per-user single-instance forwarding collects nearby shell selections and prevents duplicate tray applications.

Validation: 74 automated tests passed, and self-contained Release publish succeeded. Dark/light wheel and preferences, image resize preview, PDF page editor and result panel were visually reviewed. A reordered PDF saved through the UI was independently checked with Poppler: two pages, with the portrait page first as selected. Final installed version is 1.2.0 and its UI assembly hash matches the published package. A second installed launch forwarded two files, exited with code 0 and left only the original tray process running. This check exposed and corrected a WPF StartupUri null-assignment error before completion.

Broader Windows 10/11 Explorer behavior, mixed-monitor DPI layouts and assistive-technology coverage remain manual release validation work. No numerical UX rating or production-complete claim is implied.

## Version 1.3 — activity, recovery and distribution

Added per-job cancellation and original-parameter retry, searchable Activity, optional local history, interrupted-job recovery, session privacy defaults, first-run guide, quiet progress preferences and next-launch concurrency limits. Fixed false modifier activation and unrelated Explorer selection fallback. Added Explorer taskbar/tray recovery, a native self-contained installer and manifest-based uninstallation, source/portable packages, checksums and Windows CI.

Validation: 97 core/installer tests plus one real WPF template regression test pass. A two-image operation was executed through the wheel; Activity displayed the resulting combined PDF. Independent Poppler inspection confirmed two pages in a real 4,993-byte PDF. Native setup installed version 1.3.0 and registered the Windows uninstall entry, retaining existing theme, shortcuts, startup and output preferences. A secondary installed launch exited 0 and left the original single process running. Remembered history remained disabled and no activity.json was created. The installed quick guide and Activity UI were visually reviewed. A read-only WPF progress binding error found during this review was fixed and covered by the desktop regression test.

The release script bundles a pinned .NET 10.0.13 runtime (from Microsoft's release metadata) and removes stale publish outputs before packaging. NuGet's current vulnerability feed reported no known vulnerable core dependencies. Code signing, clean-machine/uninstall validation, broad Explorer/mixed-DPI behavior and assistive technology review remain release gates.
