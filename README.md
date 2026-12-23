# Fliquora

**Offline file tools for Windows, one drag away.** Convert, compress, scan, print and automate files without uploading them anywhere.

[العربية](#العربية) · [Build](#build-from-source) · [Contribute](CONTRIBUTING.md) · [Changelog](CHANGELOG.md)

Fliquora puts common file jobs in one free desktop app, with Arabic and English OCR built in. Your files stay on your computer, and originals are never overwritten.

## What it does

| Area | Features |
| --- | --- |
| **Images** | JPG, PNG, WebP, AVIF, BMP, TIFF and ICO output; HEIC and GIF input; resize, crop, compress, remove metadata |
| **PDF** | Merge, split, reorder, rotate, crop; export to Word, HTML, RTF, text and images |
| **Scan and OCR** | Edge detection, perspective and shadow correction, searchable PDFs in Arabic and English |
| **Office** | Data and text exports without Office; layout PDF when Microsoft Office is installed |
| **Video and audio** | Convert, trim, compress to a target size, change speed, extract audio (through FFmpeg) |
| **Printing** | Print desk for mixed files: booklets, 2 or 4 pages per side, duplex, ranges, presets |
| **Automation** | Saved multi-step actions and watched folders, for example Photos → PDF → OCR |

## How it works

1. Start dragging files in Explorer.
2. Tap **F6** to convert, **F7** for tools or **F8** for actions. Some laptops need Fn.
3. Drop the files on the action you want.

You can also open the wheel from the tray icon or the Explorer context menu. Shortcuts can be changed in Preferences.

## Status

Fliquora is a **beta** for Windows 10/11 x64. This repository has no installer download yet, so build it from source for now. Known limits:

- PDF to Word reflows text. It does not keep the exact layout, and OCR results need review.
- PDF compression flattens pages into images, so text is no longer selectable.
- PDF crop hides content but does not delete it. Do not use it for redaction.
- Image editing uses only the first frame of animated files.
- Mixed-DPI screens, screen readers, physical duplex printers and clean Windows installs need wider testing.

Details for each version are in [docs](docs) and [CHANGELOG.md](CHANGELOG.md).

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet restore Fliquora.slnx
./Installer/Prepare-Media.ps1
dotnet run --project Fliquora.Desktop.csproj
```

`Prepare-Media.ps1` downloads a checksum-pinned FFmpeg build. Skip it if you do not need video or audio.

To run the tests, follow the steps in [CONTRIBUTING.md](CONTRIBUTING.md#set-up).

`./Installer/Build-Release.ps1` runs the tests and creates a local installer and portable ZIP. Read the [licensing notes](docs/LICENSING.md) before sharing those packages.

## Project layout

| Path | Contents |
| --- | --- |
| `src/Fliquora.Core` | Converters, OCR, job queue and automation |
| `Views`, `UI`, `Themes` | WPF interface |
| `Interop`, `Printing`, `Tray` | Windows integration |
| `Installer` | Setup app and build scripts |
| `test` | Core, desktop and script tests |

## Help wanted

Good places to start: testing on different Windows machines and printers, accessibility, Arabic OCR quality, an Arabic interface and more input formats. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE). Third-party components keep their own licenses; see [Notices](Notices/README.md) and [licensing notes](docs/LICENSING.md).

Tangerine for Mac was a reference for this project. Fliquora is independent and has no affiliation with it.

## العربية

<div dir="rtl">

**Fliquora** برنامج Windows مجاني ومفتوح المصدر للتعامل مع الملفات من غير إنترنت. بيحوّل ويضغط الصور وملفات PDF والفيديو، ويطبع، ويحوّل المستندات الممسوحة لـ PDF تقدر تبحث فيه بالعربي والإنجليزي.

ملفاتك مش بتترفع على أي موقع، والملف الأصلي مش بيتغيّر.

**طريقة الاستخدام:** ابدأ اسحب الملفات، واضغط **F6** للتحويل أو **F7** للأدوات أو **F8** للإجراءات، وسيب الملفات على الأمر اللي عايزه.

البرنامج لسه نسخة تجريبية. تقدر تساعد بالتجربة أو الترجمة أو الكود، وتقدر تكتب المشاكل والاقتراحات بالعربي. التفاصيل في [دليل المساهمة](CONTRIBUTING.md).

</div>
