# Fliquora privacy notice

Last updated: 23 October 2026. Applies to the current desktop application.

Fliquora converts and edits files locally on your Windows computer. It does not upload your files, use remote conversion APIs, include advertising, or send application analytics. File processing works without a network connection. Downloads, GitHub, Microsoft Store and Windows services may use the network independently; their operators' privacy policies apply to those services.

## What is stored locally

- Preferences are stored under `%LOCALAPPDATA%\Fliquora`.
- `printing.json` stores your last selected printer/layout and named presets. It does not store document contents or source paths. Last-used copies/ranges/filters reset; named presets intentionally preserve copies and ranges. Office print preparation creates temporary local PDFs under a per-session FliquoraPrintDesk directory; normal close removes them, but interruption may leave copies. Optional printed labels contain source filenames/page numbers.
- Recipes, wheel favorites and watched-folder rules are stored in `automation.json`, including chosen input/output paths, file-type filters and processing settings. `watch-journal.json` stores processed local paths, byte lengths and last-write timestamps to avoid repeating completed work. These files are local and are not sent to the developer.
- Activity is held in memory by default. If you enable remembered activity, file paths, operation parameters, output paths, status and errors are stored locally. Turning this preference off removes the saved activity metadata. Clearing history does not delete your original files or completed outputs.
- Crash logs may contain exception details and local file paths. Review and redact logs before sharing them. The application does not automatically send logs to the developer.
- Temporary files and intermediate outputs are created locally during processing. Originals are preserved by default. Failed and cancelled jobs attempt to remove their own temporary outputs; interrupted processes can leave temporary files behind.
- The guided tour generates a sample photo and converted copies in a private temporary folder. It does not use your personal files, custom output-folder preference or normal Activity history. Tour files are removed when it finishes, after any sample conversion completes; interrupted processes or locked files may leave temporary data behind.

## Permissions and external tools

Editable PDF document exports extract text locally and use the bundled Arabic/English OCR engine for scanned pages. Generated Word/HTML/RTF files contain that local text; no remote service is contacted. The basic DOCX-to-PDF fallback reads passive Open XML body content locally and renders it without starting Office. Conversion warnings describe layout limitations.

The application runs as the current Windows user. Optional Explorer and startup integration create per-user Windows registrations in the direct installer edition. Media tools and Arabic/English OCR run locally with bundled models. Optional folder workflows observe Windows filesystem events for folders you select and run only while Fliquora is running. Selected Office exports use your installed desktop Office application; Office's own settings and privacy practices remain applicable.

Printing sends rendered document pages to the Windows spooler and the printer/virtual driver you explicitly choose. A network printer communicates over the network; this is not a cloud conversion service. Windows and drivers may retain spool data, job metadata or virtual-printer output according to their own settings. Fliquora does not control their retention or privacy practices. Print jobs use a generic job name with the file count. Microsoft Print to PDF stages a local output file before publishing the chosen new filename; interrupted jobs may leave their staging file. Other virtual printers can show their own save dialogs. Cancellation cannot recall pages already submitted.

## Purchases

Fliquora is free and open source. It has no billing, account sign-in or license server.

## Support and removal

Use GitHub issues without uploading private documents or unredacted logs. Report vulnerabilities privately as described in [SECURITY.md](../SECURITY.md).

Uninstalling retains preferences. To remove remaining preferences, history and logs, first quit Fliquora, then remove `%LOCALAPPDATA%\Fliquora`. This does not remove outputs saved in your document folders. Contact Microsoft or GitHub directly for data those services hold.
