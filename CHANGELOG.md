# Changelog

## Unreleased

- Release the Fliquora source under the MIT License, with contribution and security guides and CI.

## 1.11.0 — 2026-10-30

- Add offline PDF → DOCX/HTML/RTF with automatic Arabic/English OCR for scanned pages; add WebP/TIFF page-image exports.
- Add an Office-free DOCX body-content PDF fallback with explicit layout/rasterization limits; prefer Microsoft Word's layout backend when available.
- Simplify Print: large persistent preview, immediate settings for all files, optional selected-file customization, highlighted layouts and inline validation. Retain safe queue submission and real printer selection.
- Bound PDF render/text exports and cover malformed input, cancellation, unique outputs, scan OCR and document round trips.

## 1.10.0 — 2026-10-25

- Replace the print entry point with a grouped desk: independent settings, colored groups, multi-selection, reordering and explicit Apply before Print all.
- Add booklet imposition with blank padding and left/right binding, plus optional filename/page labels. Retain copies, ranges, N-up, grayscale, duplex, quality and presets.
- Prepare Office print copies using the registered Microsoft Office backend; show failures before any submission.
- Preflight all groups, snapshot submission settings and require explicit reprint after uncertain failure. Verify actual Windows-spooled PDFs and source hashes.

## 1.9.0 — 2026-10-23

- Add a Print wheel/tab with direct drag-hover/drop entry for PDFs, photos and mixed selections. Always review before sending.
- Add native Windows printer discovery/selection/refresh, last-printer memory, capability-based duplex/color/paper choices, copies/ranges, orientation, grayscale, 1/2/4-up layouts, odd/even/reverse order, raster quality and local presets.
- Add asynchronous preview/spooling, bounded image/PDF rendering, cancellation between pages, original read locks, software collation and duplex copy padding. Microsoft Print to PDF asks for a new output filename.
- Verify actual Windows-spooled PDFs, grayscale content, mixed PDF/photo printing, page order/copies/landscape, pre-cancellation, original hashes and UI validation. Physical printer/duplex hardware remains a manual check.

## 1.8.3 — 2026-10-22 (local)

- Guide folder setup through Folders → Actions → Review, with retained drafts, clear Next/Back navigation and validation before advancing.
- Create folders only after final review; hide empty action pickers and explain empty/all-added states. Explain that editing a shared saved action affects other folders using it.
- Filter compatible actions before appending, explain why ZIP is last, and make replacing a folder's action list with the PDF/OCR example explicit and cancellable.
- Extend WPF coverage for navigation, invalid input/output nesting, retained selections, inline creation/cancel and final-save-only side effects.

## 1.8.2 — 2026-10-22

- Separate structural step compatibility from installed processor availability; allow Photos → PDF → OCR, preserve intermediate result types, and explain the exact failing step. Add a ready-made searchable-PDF action and compatible next-step choices.
- Let folders run multiple saved actions in order, with inline action creation/editing, reorder controls, final-result summaries and a single atomic output. Existing single-action rules migrate without losing their settings.
- Introduce compact workflow navigation, permanent manual/automatic explanations, numbered steps, content-sized buttons and contextual secondary commands. Show Arabic / English language names throughout action details.
- Replace an incorrectly downloaded OCR font symlink with the real pinned TrueType font, validate it before advertising OCR, and test the font embedded in generated searchable PDFs.
- Protect live tutorial sessions against unrelated file drops and stale demonstration cleanup. No new dependency or video asset is added.
- Detect WPS aliases replacing Microsoft Office automation registrations; advertise Microsoft print-layout exports only with the supported registered server. Keep Office-independent tools available.

## 1.8.1 — 2026-10-22

- Replaced the abstract animation with guided practice on the actual wheel, real sample-file drag data, a real PNG-to-WebP demonstration and an actionable result. Sample processing is isolated from personal output preferences/history and temporary files are cleaned when the tour ends.
- Rebuilt Saved actions and Automatic folders around explained outcomes, editable starter examples, visible input/step/output summaries, contextual controls and safe batch/filter defaults. Added direct Tools-wheel discovery and simpler size/scan language.
- Extended bounded output-publication retries for temporary Windows file locks, preserved cancellation and added a specific locked-output error.

- Fix idle updates being blocked by the read-only welcome guide: it now closes automatically during update shutdown.
- Query the running application's update readiness and distinguish unsaved preferences/editors from queued/running conversions. Both remain protected; Setup never force-terminates the application.
- Show an explicit close-the-guide instruction when upgrading older releases that cannot dismiss it automatically.
- Add request/reply IPC regressions and an installed upgrade test with the real guide visible.

## 1.8.0 — 2026-10-22

- Added local multi-step recipes with safe intermediate handling, configurable steps, final ZIP/PDF packaging and queue/retry integration.
- Added measured target-size image/video compression, an actual image preview, bitrate estimates and bounded two-pass video encoding.
- Added wheel action ordering/visibility and compatible recipe favorites.
- Added document-edge detection, perspective/manual-corner correction, shadow reduction and offline Arabic/English searchable scan PDFs.
- Added event-driven local folder workflows, folder creation, manual batches, readiness checks, loop/link guards and a durable completion journal.
- Added a lightweight six-step animated tutorial with Pause/Replay, accessible text, real-file practice and setup/update launch integration.
- Renamed owned projects, namespaces, solution and scripts to Fliquora; retained existing Fliquora settings. x64 packaging excludes unused x86 OCR libraries and verifies pinned OCR inputs.
- See docs/RELEASE-1.8.md for limits.

## 1.6.0 — 2026-10-20

- Fixed Office validation falsely rejecting empty embeddings directories and ordinary web hyperlinks; recursively validated passive chart workbooks while retaining active/external-content checks.
- Restored tested Excel print-layout PDF alongside Office-free Data PDF. Added native CSV/TSV, sheet summary and image extraction without Excel.
- Added PowerPoint text/notes and image extraction, notes PDF and four-slide handout PDF. Fixed COM PrintRange marshaling.
- Added read-only PowerPoint recovery for the observed corrupt-content error, with visible review warnings preserved in Activity; verified the selected real presentation without changing its original bytes.
- Extended video speed to 4× with chained audio tempo filters and added horizontal mirror.
- Added conversion, package safety, cancellation, review-warning persistence and actual-file regression coverage. See docs/FEATURE-RESEARCH.md for backend requirements and limits.

## 1.5.3 — 2026-10-20

- Original Fliquora material now carries a proprietary license permitting free use of official binaries while restricting copying, resale and republishing, subject to prior permissions, third-party licenses and applicable law.
- Setup displays the license and requires acceptance. Silent setup requires `--accept-license`.
- Earlier releases and their licenses are not changed.

## 1.5.2 — 2026-10-20

- Added click-away dismissal even when the wheel opens without activation or drag shortcuts are disabled. The mouse observer runs only while the wheel is visible and never suppresses the destination click.
- Transparent space outside the wheel/cards dismisses it; clicks on its controls remain inside. Releasing an incoming file drag outside also dismisses it without changing the source drag operation.
- Kept editing/file dialogs protected, allowed hiding the wheel while conversions continue, stopped hover paging on dismissal, and rejected stale click events after reopening.
- Added image/PDF/video/audio/text/archive icons and concise dismissal hints. Added regression coverage for inactive windows, modal protection, incoming drag releases, header drags and listener cleanup.

## 1.5.1 — 2026-10-20

- Replaced the tall preferences page with a compact 720×620 window and General, Shortcuts, Output and Activity tabs. Each page scrolls independently; Save/Cancel remain visible on short screens.
- Fit the initial window inside its monitor's working area using its DPI. Kept all saved values and shortcut drafts across tab navigation, cancelled shortcut capture on tab changes, and revealed the output tab when its folder is invalid.
- Added WPF regression checks for every tab at a reduced window height, draft retention, shortcut recording and footer placement.

## 1.5.0 — 2026-10-20

- Introduced Fliquora branding, an original vector icon and a teal theme. Migrated saved preferences and replaced Explorer/startup/desktop entry points.
- Added a combined ZIP job for mixed files/folders, duplicate-name handling, empty folders, cancellation and safe staged extraction.
- Added a mouse-selected crop with free/preset ratios, repositioning and relative batch crops.
- Bundled checksum-pinned FFmpeg/FFprobe. Added real video/audio formats, compression, trimming, speed, audio extraction, mute, frame export, contact sheets, rotation, grayscale, reverse and audio normalization/mono.
- Added native XLSX Data PDF (flattened cached values), isolated installed-Excel worksheet CSV, and installed-PowerPoint PDF/PNG/JPG exports, with external-content checks and bounded cleanup. Excel print-layout PDF is not advertised because its Office backend was unreliable locally.
- Added regression tests that decode real media, inspect crop pixels/archive entries and validate exported Office pages/images.
- Separated the uninstaller from the full installer payload to reduce installed size.

## 1.4.0 — 2026-10-20

- Added Windows-friendly F6/F7/F8 defaults for new users and an explicit Classic Shift/Alt/Ctrl preset; existing saved bindings are preserved.
- Added custom shortcut recording, modifier combinations, F1–F12, modified letters/numbers, per-wheel Disabled, live duplicate validation, Restore saved and a local assignment checker.
- Replaced single-modifier routing with exact chord matching. Modifier-only chords activate on release to avoid selecting a partial chord; key repeats and extra keys cannot fall back to unrelated wheels.
- Updated wheel tooltips and the guide for customized/disabled shortcuts. Added core chord and WPF preference regression coverage.

## 1.3.0 — 2026-10-19

- Added a searchable/filterable Activity center with per-job cancellation, original-parameter retries, output opening/reveal and clear-finished controls.
- Added opt-in local activity persistence, interruption recovery and bounded finished history. Retried attempts no longer inflate unresolved failure counts.
- Separated progress dismissal from cancellation, added quiet progress preferences and made concurrent batches share accurate aggregate progress.
- Added the first-run quick guide, tray access to guide/activity, and configurable parallel limits for the next launch.
- Fixed modifier activation without a drag and removed unrelated Explorer-window selection fallbacks. Actual OLE drops remain authoritative.
- Added tray recovery after Explorer restarts and proper context-menu multi-selection registration.
- Added a native self-contained EXE installer, idle-only upgrade shutdown, uninstall registration, manifest-based removal, portable/source ZIPs and checksums.
- Added MIT licensing, contribution/security guidance, Windows validation matrix, issue template and Windows CI packaging.
- Added real desktop template regression coverage after catching a read-only progress-binding failure during UI QA.

## 1.2.0 — 2026-10-19

- Redesigned radial menu with six actions per page, vector icons, thumbnails, larger labels and clear hover/keyboard states.
- Added dark, light and system themes with shared resources for the wheel, settings, shelf and result panel.
- Added image editing previews with dimensions, aspect lock, crop ratios and compression quality.
- Added PDF page thumbnails, inclusion controls and page reordering.
- Improved batch progress, result sizes, output opening/reveal actions and error details.
- Rebuilt the shelf with file thumbnails, per-item removal and an always-on-top toggle.
- Wired configurable shortcuts, output folders and context-menu preferences to behavior; made preference writes atomic.
- Added per-user single-instance forwarding and nearby shell-selection coalescing.
- Added per-monitor placement and an activation movement guard.
- Verified 74 automated tests and real UI workflows. Installed package includes the .NET runtime and native backends.
