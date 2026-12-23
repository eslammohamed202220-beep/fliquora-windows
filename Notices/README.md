# Third-party components

This application uses the following offline processing components. Their authors retain all rights under their respective licenses. No endorsement is implied.

- PDFsharp 6.2.4 — empira Software GmbH, MIT. https://github.com/empira/PDFsharp
- PdfPig 0.1.16 — PdfPig contributors, Apache-2.0. https://github.com/UglyToad/PdfPig
- PDFtoImage 5.4.0 — sungaila, MIT. https://github.com/sungaila/PDFtoImage
- PDFium native binaries 152.0.7961 — bblanchon (packaging: Apache-2.0), Chromium/PDFium authors (BSD-style plus bundled third-party components). https://github.com/bblanchon/pdfium-binaries and https://pdfium.googlesource.com/pdfium/
- SkiaSharp 4.150.1 and its native assets — Microsoft and Skia contributors; see bundled license. https://github.com/mono/SkiaSharp
- Magick.NET 15.0.0, ImageMagick 7.1.2-33 and bundled codecs — Dirk Lemstra, ImageMagick Studio LLC and codec authors. Full upstream notice and licenses are in Magick.NET-Notice.txt. https://github.com/dlemstra/Magick.NET
- Microsoft .NET 10 Windows Desktop runtime and dependency injection/logging abstractions — Microsoft/.NET contributors. Runtime license and third-party notices are included in the published runtime files.
- System.Drawing.Common and Microsoft.Win32.SystemEvents from the bundled .NET Windows Desktop runtime — Microsoft/.NET contributors, MIT. Used for native Windows printer settings, GDI+ rendering and spooling. See Microsoft-Printing-MIT.txt and https://github.com/dotnet/winforms . No additional Windows Forms UI runtime is required by the application.
- Tesseract .NET wrapper 5.2.0 — Charles Weld, Apache-2.0; includes InteropDotNet (Andrey Akinshin, MIT). See Tesseract-Wrapper-License.txt and the unmodified upstream ReadMe for attribution. https://github.com/charlesw/tesseract
- Tesseract OCR 5.2 native engine and Arabic/English tessdata_fast models — upstream authors, Apache-2.0. https://github.com/tesseract-ocr/tesseract and https://github.com/tesseract-ocr/tessdata_fast
- Tesseract glyphless PDF font — Tesseract authors, Apache-2.0. The actual TrueType font is pinned from tessconfigs commit 3decf1c8252ba6dbeef0bf908f4b0aab7f18d113: https://github.com/tesseract-ocr/tessconfigs/blob/3decf1c8252ba6dbeef0bf908f4b0aab7f18d113/pdf.ttf . See Tesseract-Apache-2.0.txt.
- Leptonica 1.82.0 native image library — Leptonica contributors, BSD-style; see Leptonica-License.txt. https://github.com/DanBloomberg/leptonica
- Microsoft Visual C++ x64 redistributable release DLLs, unmodified from the licensed Visual Studio REDIST directory, are bundled app-locally for offline OCR. See Microsoft-VC-Redistributable.txt and https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution . They retain Microsoft's license terms. No debug runtimes are distributed.

Unmodified upstream license texts are included alongside this file. NuGet package identities are pinned in the source project. The ImageMagick HEIC backend is decode-only.

FFmpeg/FFprobe 9.0.2 essentials Windows build, provided by Gyan, is used as separate executables under GPLv3. See FFmpeg-GPLv3.txt and FFmpeg-Build.txt for the complete upstream configuration, libraries and source commit (946fcce07b). Binary provider: https://www.gyan.dev/ffmpeg/builds/. FFmpeg source: https://github.com/FFmpeg/FFmpeg/commit/946fcce07b. Preparation is pinned by SHA-256 in Installer/Prepare-Media.ps1. These executables are not covered by the application's MIT License. Their GPLv3 rights and obligations remain independent and are not restricted by it. Public binary redistribution requires the full corresponding-source/license obligations for this build and its linked dependencies; upstream links alone are not asserted to satisfy them.
