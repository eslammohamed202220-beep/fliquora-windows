# Fliquora 1.9 — Print for PDFs and photos

**Print** is a fourth wheel tab. Hover it during a supported file drag, then drop on a print action, or drop directly on the tab. Choose any Windows-installed printer and review the preview before clicking Print. No file is printed just by selecting a tab or changing settings. CLI `--print` opens the same review dialog.

Everyday / Office draft / Handout make common jobs quick. Standard controls cover copies, global page ranges, supported paper, portrait/landscape, color/grayscale and automatic two-sided printing when reported by the driver. N-up fits 1, 2 or 4 pages on each side. More options covers odd/even pages, reverse order, shrink-to-fit original size and 200/300 DPI rendering. Presets remember printer/layout without stale copy counts, ranges or filters. Missing-preset printers require explicit reselection.

The queue list reflects Windows registrations, including network/virtual printers; it does not prove a physical connection or online status. Refresh reloads it. Grayscale is rendered by the application even if the driver lacks a monochrome setting. Microsoft Print to PDF uses an explicitly selected new path; other virtual drivers can show their own save dialogs.

The print document follows selection order. File read locks preserve originals until the dialog closes. PDF permissions are checked. Rendering is on demand, with a 40-megapixel per-page bound, 200 files / 1,000 source pages / 5,000 output sides maximum. Copies are software-collated; odd-sided duplex copies are padded to avoid mixing copies on the same sheet. Native Windows printing uses the existing desktop runtime and existing PDF/image engines; no external service, browser runtime or new media model is added.

## Verified and remaining

Tests submit real jobs to Microsoft Print to PDF and inspect the resulting PDFs: two photos on one side, grayscale pixels, mixed PDF/photo input, requested ordering, two collated copies and landscape. They verify original hashes, explicit cancellation before sending, profile persistence, safe range resets, multi-printer selection and UI preview validation. Full app regressions also run. Evidence is under artifacts/qa/1.9.0.

No physical printer is installed on the development workstation. Physical output, automatic duplex hardware, driver-specific tray/margins, network printers, paper-error conditions and wider Windows/DPI matrices still require manual checks. Print success means accepted by Windows spooling, not physical completion. Cancellation cannot recall already-spooled pages and may wait for the driver to return. Before retrying a failed/interrupted job, inspect the Windows print queue to avoid duplicate paper.

PDF printing rasterizes pages; it does not preserve a vector/text spool. Images use their first frame. Preview is a lower-resolution approximation with a nominal 0.2-inch margin; actual output respects driver hard margins. Original-size mode shrinks oversized pages. Office documents must be converted to PDF first. There are no booklet, crop-mark, color-management/proofing, ID-card sheet, manual duplex wizard, price-per-page or payment features in this release.

References: [Windows printing overview](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/documents/printing-overview), [PrintDocument](https://learn.microsoft.com/en-us/dotnet/api/system.drawing.printing.printdocument), [PrinterSettings](https://learn.microsoft.com/en-us/dotnet/api/system.drawing.printing.printersettings).


