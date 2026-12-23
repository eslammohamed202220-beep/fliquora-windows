# Local feature research — 2026-10-20

Implemented and verified on this Windows workstation for 1.6.0:

| Area | Added capability | Backend and practical limit |
| --- | --- | --- |
| Excel | Print-layout PDF | Installed desktop Excel; honors print areas. Data PDF remains a separate Office-free flattened table export. |
| Excel | CSV / TSV per visible sheet | Native read-only Open XML; stored values, no formula recalculation or original number/date formatting. Up to 100 sheets, 25,000 rows, 256 columns, one million populated cells per sheet. |
| Excel | Workbook summary / embedded images | Native sheet dimensions/formula counts and unmodified embedded raster image extraction. |
| PowerPoint | Text with speaker notes / embedded images | Native read-only Open XML, declared slide order; up to 1,000 slides / 5,000 embedded raster images. No OCR or remote image downloads. |
| PowerPoint | Notes PDF / four-slide handout PDF | Installed desktop PowerPoint fixed-format exporter; desktop Office is not bundled. |
| PowerPoint | Recovery of the observed corrupt-content opening error | Standard open first; on HRESULT 0x80070570 only, PowerPoint Open2007 repairs a read-only in-memory copy. A persistent result warning asks the user to review exported content. Original bytes are preserved. Recovery is not guaranteed for other damaged files. |
| Video | 2.5× / 3× / 4× speed; horizontal mirror | FFmpeg. Audio tempo factors above 2 are chained, with output duration checked by FFprobe. |

The empty `embeddings/` directory rejection was a validation bug. Directory records no longer count as embedded objects. Passive embedded XLSX chart data is inspected recursively. HTTP/HTTPS/mailto hyperlinks are accepted without being followed. Macros, executable OLE objects, external data links and external-service formulas remain rejected. Failed or cancelled exports remove their staging output.

Primary references:

- [Excel ExportAsFixedFormat](https://learn.microsoft.com/en-us/office/vba/api/excel.workbook.exportasfixedformat): workbook print-layout PDF and print-area handling.
- [PowerPoint ExportAsFixedFormat](https://learn.microsoft.com/en-us/office/vba/api/powerpoint.presentation.exportasfixedformat) and [output types](https://learn.microsoft.com/en-us/office/vba/api/powerpoint.ppprintoutputtype): notes pages and four-slide handouts. A real COM PrintRange avoids ambiguous dynamic null argument marshaling.
- [PowerPoint Open2007](https://learn.microsoft.com/en-us/office/vba/api/powerpoint.presentations.open2007): read-only open-and-repair support.
- [Open XML slide text](https://learn.microsoft.com/en-us/office/open-xml/presentation/how-to-get-all-the-text-in-a-slide-in-a-presentation) and [shared strings](https://learn.microsoft.com/en-us/office/open-xml/spreadsheet/working-with-the-shared-string-table): local text and cell-value extraction.
- [FFmpeg filter reference](https://ffmpeg.org/ffmpeg-filters.html#atempo): tempo chaining avoids sample skipping for a factor above 2.

Useful next candidates: selected-sheet/slide export with previews, video crop/region selection, and saved batch recipes. These need their own tested dialogs and cancellation behavior. OCR and Office-free layout conversion require extra backends and redistribution review. None of these future features is advertised as shipped or sold as Pro.
