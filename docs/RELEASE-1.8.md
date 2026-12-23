# Fliquora 1.8 beta — local workflows

## Recipes

Open **Workflows** using the connected-boxes icon on the wheel or **Workflows & wheel favorites** in the tray menu. Add a recipe, configure its steps, reorder them and save. The starter templates are editable: Client images, Searchable scans and Video for upload.

Supported steps: image resize (fit inside bounds without upscaling), image conversion, removal of image metadata including GPS, safe filename patterns, compression to a maximum size, video/audio conversion, combined image PDF, Scan/OCR PDF and a final ZIP. Use `{name}` and `{index}` in filenames. ZIP must be last. Each step receives the previous result; invalid type sequences do not appear for a file selection.

Recipe executions are one queued operation per selection. A copy of all recipe settings is captured for execution/retry. Intermediate files stay in a job-specific temporary workspace; completed earlier steps are released as the pipeline advances to reduce temporary disk usage. Only final files are published, together in a uniquely named results folder. Originals and existing outputs are preserved. Cancellation/failure attempts to remove private intermediate/staging files.

## Target size

Tools → **Target size** on supported images/video accepts KB or MB per output file. Images use a bounded search for an encoded result under the actual byte limit, subject to a configurable quality floor. The dialog previews the actual first-image result, size and quality. Dimensions are kept; JPG/WebP/AVIF retain their format and other supported images become WebP. Metadata is removed and multi-frame images use their first frame.

Video output is H.264/AAC MP4 using two-pass encoding, a maximum resolution and no upscaling. The dialog shows a source frame and bitrate estimate, not a rendered quality preview. Final bytes and readable duration/streams are checked before publication; one lower-bitrate retry is bounded. Impossible targets fail instead of truncating files or silently exceeding the limit. Trim/resize or increase the size when needed. Existing quality-based compression remains available.

## Your wheel

Workflows → **Your wheel** lets you select a file family, reorder relevant actions and hide actions. Ordering/visibility are saved per wheel. Compatible saved recipes can appear on Tools; each recipe also has a Show on wheel setting. Runtime capability checks still decide availability. Recipes can also be run with file selection directly from Workflows.

## Scan and OCR

Scan PDF supports existing photos and PDFs, document-edge detection, perspective correction, manual four-corner adjustment, local shadow normalization, deskew, color/grayscale/black-and-white and optional offline Arabic/English OCR. Selectable text is generated with the bundled Tesseract engine and compact language models. Several inputs produce one PDF in selection order.

Edge detection is conservative and works best for light paper against a contrasting background. It is not guaranteed on every photograph. Without a confident outline the original frame is kept. Manual corners are applied proportionally to every selected page. Review a representative page before processing a varied batch. OCR accuracy depends on resolution, language, font, page layout and lighting; review recognized text. Cancellation is checked between OCR pages, not inside a native recognition call. Camera/scanner-device capture is not included.

Existing bounds remain: PDF scanning at 200 DPI, at most 500 pages per job and 40 megapixels per page/image. Without OCR, the result is an image PDF. With OCR it has an image layer and recognized text; original selectable text/layout is not preserved as editable original content. PDF Crop still hides margins without deleting hidden content and is not redaction.

## Folder workflows

Choose an existing local input folder or type a new path in the editor; new folders are created on Save. Choose a recipe, extensions, optional subfolders and a separate output folder. Output locations cannot be inside any watched folder. Linked folders/files and network shares are rejected.

Windows file events trigger bounded readiness checks. A durable local journal records completed input size/last-write fingerprints so normal restarts do not repeat completed files. By default existing files are baselined at first activation; Process existing includes them. Unprocessed arrivals while the app is closed are discovered on later startup after initial activation. This is metadata-based change detection, not a full content-hash audit.

Use **Manual batch** and **Run pending batch** when multiple arrivals should become one ZIP/PDF. Automatic mode processes stable arrival groups; it cannot know when a user has finished adding a logical set. Locked files, incompatible selections and failed jobs remain pending with an explanation. Use Run pending batch after resolving the issue. Pause/resume or edit from Workflows. Fliquora must be running; launch at sign-in is optional.

Folder jobs use the normal queue, cancellation, progress and Activity. Changing only wheel favorites does not restart unchanged folder sessions. Configuration changes affecting an active folder/recipe cancel that session's work before replacing it. Pending files are rediscovered from inputs/journal. Limits: 30 folder workflows, 100 recipes, 12 steps per recipe, 1,000 pending files per active session and a startup scan guard at 10,000 matching files.

## Animated first-run guide and branding

The guide now has six illustrated animated steps, with Pause/Replay, saved shortcut labels, instructions for recipes/compression/OCR/folders and a real-file practice drop target. Animations are original WPF vectors rather than large video downloads and respect Windows reduced-motion settings. They are explicitly labeled as a guide, not a simulated conversion. Reopen the guide from the tray; the installer's Open Fliquora button opens it after setup/update.

Projects, namespaces, solution, scripts, temporary prefixes and owned code use Fliquora consistently. The solution is `Fliquora.slnx`; desktop project is `Fliquora.Desktop.csproj`. Existing Fliquora settings/registrations/install directory are retained. Direct migration from the pre-rebrand profile has been retired; that old app was previously uninstalled on the development workstation. Historical research and third-party product names remain accurate.

## Footprint and distribution

Reuses existing Magick.NET for document correction and existing FFmpeg for target-size video. No OpenCV, browser runtime, cloud API or video tutorial assets were added. Arabic/English models total about 5.3 MiB before compression; x64 OCR native libraries total about 6.6 MiB. The x86 OCR binaries are excluded from the x64 package. Small app-local release VC runtime DLLs avoid an administrator-level prerequisite installer. Model/native inputs are checksum-verified by `Installer/Prepare-Ocr.ps1`.

Original application licensing and third-party component licenses are unchanged in scope. Publisher signing, dependency redistribution review, clean-machine/DPI matrix and Store certification remain open; this is a beta.
