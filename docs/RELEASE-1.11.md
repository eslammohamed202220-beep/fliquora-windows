# Fliquora 1.11 — document conversion and simpler printing

## Document exports

PDF conversion now offers **Word (DOCX), HTML and RTF**, alongside TXT, Markdown, PNG and JPG. WebP and TIFF page images are also available, one image per page in a new folder. Editable exports preserve text and page boundaries, not original columns, tables, graphics or exact layout. Scanned pages use the existing local Arabic/English OCR models automatically; recognition needs review. A scan with no recognized text fails clearly instead of creating a misleading empty Word document. No files are uploaded and no new runtime dependency/model was added.

**DOCX → PDF** uses Microsoft Word's layout export when that backend is available. Otherwise a built-in body-content renderer exports basic paragraphs, tables and supported embedded images, including Arabic text. Its pages are rasterized and repaginated: headers, footers, fields, floating drawings and advanced formatting are not preserved. The result reports these limits. The same fallback can prepare Word files in the print queue, with a review-layout warning. Excel/PowerPoint layout exports still require their corresponding Microsoft Office backends.

Editable PDF exports are bounded at 256 MB, 500 pages and ten million extracted characters. Page-image exports are bounded at 1,000 pages and 40 megapixels per rendered page. Text-only export is bounded at 1,000 pages/ten million characters. PDF compression now checks page render dimensions before allocation. Originals are preserved, outputs use unique names and failed/cancelled operations clean their own staging paths.

## Print

The default workflow is **add files → choose a printer/settings → review → Print all files**. Settings update every pending file immediately; there is no extra Apply step. A large preview stays visible beside the queue and settings, with side navigation. The active Normal/2-per-side/4-per-side/Booklet layout is highlighted. Copies, color, sides and per-file page ranges are visible; paper, orientation, quality, binding and presets are under More settings. Invalid input displays an inline explanation and blocks submission.

For different setups, enable **Customize selected files** and select the affected rows. Changes then update only those files, with colored groups and settings summaries. Turning customization off deliberately applies the currently displayed setup to all pending files. Removing a file affects selected queue rows rather than silently removing the whole queue. Queue preflight, immutable submission snapshots, explicit retry safeguards, original read locks and fresh-sheet document boundaries remain in place. Booklet still needs a duplex-capable printer for finished folded output; a one-sided printer produces imposed sides.

## Tests and release arrangement

Test sources now live in **test/**, and solution/build/export references point there. Generated bin/obj files stay excluded from Git and can be removed after verification. Actual Microsoft Print to PDF jobs test booklet order, different setups, copies, grayscale, preflight and original hashes. Conversion tests exercise PDF/DOCX round trips, local scan OCR, malformed PDFs, large-page rejection, cancellation, escaping and non-overwriting outputs. Arabic Word output is rendered for visual review.

This is an unsigned Windows x64 beta. Hardware printers, automatic duplex devices, network printer models and the unavailable Microsoft Office layout backends still require separate tests. No claim of universal format conversion, exact PDF reflow or zero possible errors is made.
