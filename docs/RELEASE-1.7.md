# Fliquora 1.7 beta

## New workflows

- Three-step first-run tutorial using saved shortcuts, with real file drop/selection that opens the action wheel. Reopen it from the tray guide entry.
- DOCX: layout PDF through installed Word; native body TXT/escaped HTML; body statistics, embedded raster images and property cleanup. Legacy DOC/DOCM are not supported. Native text does not preserve layout, headers, footers or comments.
- Excel Convert: layout PDF, Data PDF, CSV and TSV. Tools: workbook statistics, embedded images, property cleanup.
- PowerPoint Convert: PDF, slide PNG/JPG, notes PDF and four-slide handouts. Tools: slide text/notes, presentation statistics, embedded images, property cleanup.
- Audio: MP3/WAV/FLAC/M4A/AAC/OGG/Opus conversion, normalization, mono, trim, MP3 compression at 64/96/128/192 kbps, pitch-preserving speed from 0.5–4×, fades and reverse up to five minutes. Editing saves WAV; compression saves MP3 and may not shrink an already low-bitrate source.
- Video: resize to maximum 360/480/720/1080/2160p without upscaling, vertical flip and extraction to MP3/WAV/FLAC. Existing conversions, compression, trim, speed, horizontal mirror and other video tools remain available.

Property cleanup creates a copy without common author/company/date/custom properties; it does not anonymize comments, document content or revision history. Macro, linked-resource and executable Word-field inspection happens before Office opens. Layout exports require the corresponding installed desktop Office application. Only isolated worker-owned Office processes may be stopped on cancellation.

The reported double activation came from Tangerine 1.4 and Fliquora 1.6 running simultaneously. On the development workstation Tangerine was shut down using its idle-shutdown request and removed through its own uninstaller. Fliquora's background process and Explorer command were verified separately. Legacy preferences were retained. The wheel now explains missing media backends, and Setup rejects packages missing FFmpeg/FFprobe before replacing the installed app.

## PDF crop and Scan-style PDF

Crop uses a first-page preview with free selection, a movable crop and aspect presets. The same relative crop applies to all pages, accounting for existing crop boxes and 90-degree page rotation. Selectable text is preserved. Hidden content remains in the file; crop is not redaction.

Scan-style enhances existing document photos/PDF pages with color, grayscale or Otsu black-and-white, optional deskew/crop and before/after preview. Photo batches become one PDF in selection order. PDF pages render at 200 DPI, limited to 500 pages per job and 40 megapixels per rendered page/image. Output is an image PDF without OCR. Camera capture, automatic page-edge detection and perspective correction are not included. Review contrast/crop before processing; black-and-white can lose faint detail.

## Implementation references

- [FFmpeg filter documentation](https://ffmpeg.org/ffmpeg-filters.html): chained audio tempo, fade, reverse and scaling.
- [Word read-only opening](https://learn.microsoft.com/en-us/office/vba/api/word.documents.opennorepairdialog): isolated layout PDF export.
- [ImageMagick enhancement operations](https://imagemagick.org/command-line-options/): deskew, contrast stretch and thresholding.
- Existing PDFsharp crop-box API; imported page content remains intact.

## Distribution limits

This remains an unsigned public beta. Clean-machine Windows/DPI tests, publisher signing, dependency redistribution review and Store certification remain open.
