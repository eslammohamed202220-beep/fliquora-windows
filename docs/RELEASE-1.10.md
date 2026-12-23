# Fliquora 1.10 — grouped print desk

The Print tab opens one queue for PDFs, photos and supported Office documents. Add files, select the files that belong together, choose settings, then **Apply to selected files**. The group receives a color and settings badge. Give another group different settings. **Print all files** submits the complete queue in order, keeping each file on fresh sheets. Unapplied drafts block sending.

Normal, 2-per-side, 4-per-side and **Booklet** are available. Booklet imposes reading order, pads to a multiple of four and uses landscape paper. Left and right binding are supported; right binding suits Arabic documents. A duplex-capable printer offers short-edge duplex. Without automatic duplex, the output is an imposed one-sided job, not a manual-duplex wizard. Supported paper sizes come from the selected Windows driver, including A3 where reported.

Group settings include copies, color/grayscale, sides, orientation, per-file page ranges, odd/even/reverse order, original-size shrinking and 200/300 DPI. Optional labels contain source filename and original page number, helping sort documents without implying hardware stapling. Named presets preserve copies/ranges intentionally; last-used defaults reset copies/ranges/filters. Printer/paper selection applies to the whole queue. Checkboxes, row selection, group buttons and reorder/remove controls work before sending.

Preview uses draft settings for the first selected prepared file; arrows browse imposed sides. The Preview button opens a larger view, including on compact layouts. Actual output uses driver margins, so preview is approximate. Each file is a separate Windows job; groups are submitted sequentially rather than merged into one spool job.

DOCX, PPTX and XLSX are prepared into temporary PDFs through the corresponding registered Microsoft Office backend. A functioning installed desktop Word, PowerPoint or Excel app is required. WPS registrations do not substitute for Microsoft Office. Failed preparation appears on the affected row and blocks all submission; export to PDF manually as a fallback. Existing native Office data/text tools remain available elsewhere.

## Reliability and limits

Every remaining group is validated before the first submission, and options are snapshotted for that attempt. An invalid later group cannot cause earlier files to print first. Sent files are skipped on retry. Failed/interrupted submissions require explicit **Allow reprint** confirmation: Windows may already have accepted pages. Cancellation cannot recall spooled pages and can wait for a driver call. Success means sent to Windows, not physically printed.

Sources are opened read-only. Office print copies use a private temporary directory cleaned on normal close; interruption can leave copies. Microsoft Print to PDF asks for an output folder, creates a separate uniquely named PDF per source and stages output without overwriting existing destinations. Other virtual drivers may show save dialogs.

Bounds: 200 files, 1,000 source pages, 5,000 output sides and 40 megapixels per rendered page. PDF output is rasterized; images use their first frame. Physical printer/duplex/network-model testing, hardware stapling/trays, borderless printing, color proofing, billing and manual duplex remain outside the verified feature set. No physical printer is installed here.

Automated checks exercise actual Microsoft Print to PDF spooling for mixed PDF/photo queues, independent settings, seven-page booklet padding, landscape, grayscale, collation and original hashes. Regressions cover invalid later-group preflight, immutable submission settings, duplicate submission prevention, independent new groups, named presets and compact WPF controls. Evidence is local under artifacts/qa/1.10.0 and excluded from Git.

No reference frames, branding or third-party application assets are included. No new runtime dependency, video asset or network conversion service was added.
