using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fliquora.Core.Models;
using Fliquora.Core.Converters;

namespace Fliquora.Core.Services;

/// <summary>
/// Authoritative capabilities catalog defining the conversion matrix,
/// advanced file tools, and actions for all media and document categories.
/// </summary>
public static class FliquoraCatalog
{
    public static bool IsSupportedImage(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" or ".gif" or ".webp" or ".avif" or ".heic" or ".ico";

    public static List<WheelTarget> GetTargets(IEnumerable<string> filePaths, WheelType wheelType)
    {
        var files = filePaths.ToList();
        if (wheelType == WheelType.Print) return PrintPlan.Targets(files);
        var targets=GetRawTargets(files, wheelType);
        if (wheelType == WheelType.Tools && files.Count > 0)
            targets.Insert(0, new("savedActions", "SAVED ACTIONS", "Save steps for later", "For example: resize photos → WebP → one ZIP. Choose a ready-made action or connect one to a folder.", isAction: true, isTool: true));
        if (wheelType == WheelType.Tools && files.Count > 0 && files.All(f => FliquoraCatalog.IsSupportedImage(f) || MediaConverter.IsVideo(f) && MediaConverter.Available))
            targets.Insert(0, new("targetSize", "SIZE LIMIT", "Compress to a size limit", "For example: a photo below 500 KB or a video below 20 MB. Create a measured copy and keep the original.", isTool: true));
        if(wheelType is WheelType.Conversions or WheelType.Tools && files.Count>0 && targets.All(t=>t.Id!="zip"))
            targets.Add(new("zip","ZIP","Create ZIP","Pack the entire selection into one ZIP"));
        return FilterSupported(targets, files);
    }

    public static List<WheelTarget> GetTargetsForSingleFile(string? filePath, WheelType wheelType) =>
        wheelType == WheelType.Print ? PrintPlan.Targets(filePath == null ? Array.Empty<string>() : new[] { filePath }) : FilterSupported(GetRawTargetsForSingleFile(filePath, wheelType),
            new[] { filePath ?? "preview.jpg" });

    private static List<WheelTarget> FilterSupported(List<WheelTarget> targets, IEnumerable<string> files)
    {
        var sources = files.DefaultIfEmpty("preview.jpg").ToList();
        var image = new ImageConverter();
        var targetSize = new TargetSizeConverter();
        var archive = new ArchiveConverter();
        var wordPdf = new WordPdfConverter(); var pdf = new PdfConverter(); var pdfDocument = new PdfDocumentConverter();
        var media=new MediaConverter();var office=new OfficeConverter();var spreadsheet=new SpreadsheetConverter();var nativeOffice=new OfficeNativeConverter();
        return targets.Where(t => t.IsAction || sources.All(f =>
            targetSize.CanHandle(f, t) || image.CanHandle(f, t) || pdf.CanHandle(f, t) || pdfDocument.CanHandle(f,t) || wordPdf.CanHandle(f,t) || media.CanHandle(f,t) || spreadsheet.CanHandle(f,t) || nativeOffice.CanHandle(f,t) || office.CanHandle(f,t) || archive.CanHandle(f, t))).Select(t =>
        {
            if (t.Id is "pdf" or "createPDF" && sources.All(IsSupportedImage))
            {
                t.Name = sources.Count > 1 ? "Combine images into one PDF" : "Create PDF";
                t.Description = "One PDF, one page per image, in selection order";
            }
            if (t.Id == "zip")
            {
                t.Name = sources.Count>1 ? "Combine into one ZIP" : "Create ZIP";
                t.Description = "One ZIP for the entire selection, including mixed file types";
            }
            if (t.Id == "compress" && sources.All(IsSupportedImage))
            {
                t.Name = "Compress images";
                t.Description = "Preview quality and size. Other formats become WebP; dimensions stay unchanged.";
            }
            if (t.Id == "compress" && sources.All(PdfConverter.IsPdf))
            {
                t.Title = "COMPACT PDF";
                t.Name = "Compress to image PDF";
                t.Description = "Flatten pages to 120 DPI JPEG; selectable text becomes an image";
            }
            return t;
        }).ToList();
    }
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "jpg", "jpeg", "png", "webp", "heic", "tiff", "tif", "avif", "bmp", "gif", "ico", "svg"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp3", "wav", "m4a", "flac", "ogg", "opus", "aiff", "wma", "aac"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mp4", "mov", "mkv", "webm", "avi", "wmv", "gif", "flv", "m4v"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "pdf", "docx", "txt", "md", "rtf", "epub", "html"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "zip", "tar", "gz", "rar", "7z", "tgz"
    };

    public static FileCategory DetectCategory(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return FileCategory.Other;
        if (Directory.Exists(filePath)) return FileCategory.Other;

        string ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();

        if (ImageExtensions.Contains(ext)) return FileCategory.Image;
        if (AudioExtensions.Contains(ext)) return FileCategory.Audio;
        if (VideoExtensions.Contains(ext)) return FileCategory.Video;
        if (ext == "pdf") return FileCategory.Pdf;
        if(ext=="xlsx")return FileCategory.Spreadsheet;
        if(ext=="pptx")return FileCategory.Presentation;
        if (DocumentExtensions.Contains(ext)) return FileCategory.Document;
        if (ArchiveExtensions.Contains(ext)) return FileCategory.Archive;

        return FileCategory.Other;
    }

    private static List<WheelTarget> GetRawTargets(IEnumerable<string> filePaths, WheelType wheelType)
    {
        var filesList = filePaths?.ToList() ?? new List<string>();
        if (filesList.Count == 0)
        {
            return GetTargetsForSingleFile("preview.jpg", wheelType);
        }

        if (filesList.Count == 1)
        {
            return GetTargetsForSingleFile(filesList[0], wheelType);
        }

        // Batch / Multi-file selection:
        // Find categories of all selected files
        var categories = filesList.Select(DetectCategory).Distinct().ToList();

        if (wheelType == WheelType.Actions)
        {
            return GetFileActions();
        }

        if (wheelType == WheelType.Tools)
        {
            if (categories.Count == 1 && categories[0] == FileCategory.Image)
            {
                return new List<WheelTarget>
                {
                    new("compress", "COMPRESS", "Compress Selected Images", "Batch compress images", "🗜️", isTool: true),
                    new("metadata", "METADATA", "Strip All Metadata", "Remove EXIF & GPS from all", "🏷️", isTool: true),
                    new("resize50", "SCALE 50%", "Resize All 50%", "Halve dimensions of all images", "📐", isTool: true),
                    new("createPDF", "CREATE PDF", "Merge into Single PDF", "Combine all images into 1 PDF", "📄", isTool: true),
                    new("editImage", "B&W FILTER", "Convert to B&W", "Apply black and white filter", "🌓", isTool: true)
                    ,new("cropImage", "CROP", "Crop images", "Draw a region; apply the same relative crop to every image", "✂", isTool: true)
                    ,new("rotateImage", "ROTATE", "Rotate 90°", "Rotate each image clockwise", "↻", isTool: true)
                    ,new("flipImage", "FLIP", "Flip Horizontally", "Mirror each image", "↔", isTool: true)
                    ,new("scanPDF","SCAN PDF","Scan & searchable PDF","Clean document photos into one PDF with optional offline Arabic/English text recognition",isTool:true)
                };
            }
            if (categories.Count == 1 && categories[0] == FileCategory.Pdf)
            {
                var tools = GetFileTools(FileCategory.Pdf, "pdf");
                tools.RemoveAll(t => t.Id == "pagesPDF");
                tools.Insert(0, new("mergePDF", "MERGE PDF", "Merge PDFs", "Combine selected PDFs into one in selection order", "📑", isTool: true));
                return tools;
            }
            if(filesList.All(f=>Path.GetExtension(f).Equals(".docx",StringComparison.OrdinalIgnoreCase)))return GetWordTools();
            if(categories.Count==1 && categories[0] is FileCategory.Video or FileCategory.Audio or FileCategory.Spreadsheet or FileCategory.Presentation)
                return GetFileTools(categories[0],Path.GetExtension(filesList[0]));
            return new List<WheelTarget>
            {
                new("compress", "COMPRESS", "Compress to ZIP", "Archive selected files into ZIP", "🗜️", isTool: true)
            };
        }

        // Multi-file conversions
        if (categories.Count == 1 && categories[0] == FileCategory.Image)
        {
            return GetImageConversions("");
        }

        if (categories.Count == 1 && categories[0] == FileCategory.Audio)
        {
            return GetAudioConversions("");
        }

        if (categories.Count == 1 && categories[0] == FileCategory.Pdf) return GetPdfConversions();
        if(categories.Count==1&&categories[0]==FileCategory.Video)return GetVideoConversions("");
        if(categories.Count==1&&categories[0] is FileCategory.Spreadsheet or FileCategory.Presentation)return GetOfficeConversions(categories[0]);
        if(filesList.All(f=>Path.GetExtension(f).Equals(".docx",StringComparison.OrdinalIgnoreCase)))return GetWordConversions();

        return new List<WheelTarget>
        {
            new("zip", "ZIP ARCHIVE", "Combine into ZIP", "Archive all selected files", "🗜️")
        };
    }

    private static List<WheelTarget> GetRawTargetsForSingleFile(string? filePath, WheelType wheelType)
    {
        if (wheelType == WheelType.Actions)
        {
            return GetFileActions();
        }

        filePath ??= "preview.jpg";
        string ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();
        var category = DetectCategory(filePath);

        if (wheelType == WheelType.Tools)
        {
            return GetFileTools(category, ext);
        }

        return category switch
        {
            FileCategory.Image => GetImageConversions(ext),
            FileCategory.Video => GetVideoConversions(ext),
            FileCategory.Audio => GetAudioConversions(ext),
            FileCategory.Pdf => GetPdfConversions(),
            FileCategory.Document => GetDocumentConversions(ext),
            FileCategory.Archive => GetArchiveConversions(ext),
            FileCategory.Spreadsheet or FileCategory.Presentation => GetOfficeConversions(category),
            _ => GetImageConversions(ext)
        };
    }

    private static List<WheelTarget> GetImageConversions(string currentExt)
    {
        var list = new List<WheelTarget>
        {
            new("png", "PNG", "Convert to PNG", "Lossless format with alpha transparency", "🖼️"),
            new("jpg", "JPG", "Convert to JPG", "Standard photo format with quality tuning", "📷"),
            new("webp", "WEBP", "Convert to WebP", "Modern lightweight web format", "🌐"),
            new("pdf", "PDF", "Convert to PDF", "Single-page PDF document", "📄"),
            new("bmp", "BMP", "Convert to BMP", "Standard uncompressed bitmap", "🎨"),
            new("tiff", "TIFF", "Convert to TIFF", "High-depth archival format", "📁"),
            new("avif", "AVIF", "Convert to AVIF", "Next-gen compressed image format", "✨"),
            new("ico", "ICO", "Convert to Icon", "Windows application icon", "⭐")
        };

        return list.FindAll(t => !string.Equals(t.Id, currentExt, StringComparison.OrdinalIgnoreCase));
    }

    private static List<WheelTarget> GetVideoConversions(string currentExt)
    {
        var list = new List<WheelTarget>
        {
            new("mp4", "MP4", "Convert to MP4", "Universal H.264 video", "🎬"),
            new("mov", "MOV", "Convert to MOV", "Apple QuickTime container", "🎥"),
            new("webm", "WEBM", "Convert to WebM", "Web-optimized VP9 video", "🌐"),
            new("gif", "GIF", "Convert to GIF", "Animated looping GIF", "🎞️"),
            new("mkv", "MKV", "Convert to MKV", "Matroska multimedia container", "📦"),
            new("avi", "AVI", "Convert to AVI", "Classic Windows video", "📼"),
            new("mp3", "EXTRACT MP3", "Extract Audio to MP3", "Save sound track only", "🎵", ext: "mp3"),
            new("wav", "EXTRACT WAV", "Extract audio to WAV", "Uncompressed audio track"),
            new("flac", "EXTRACT FLAC", "Extract audio to FLAC", "Lossless audio track")
        };

        return list.FindAll(t => !string.Equals(t.Id, currentExt, StringComparison.OrdinalIgnoreCase));
    }

    private static List<WheelTarget> GetAudioConversions(string currentExt)
    {
        var list = new List<WheelTarget>
        {
            new("mp3", "MP3", "Convert to MP3", "Universal audio format", "🎵"),
            new("wav", "WAV", "Convert to WAV", "Uncompressed studio audio", "🔊"),
            new("m4a", "M4A", "Convert to M4A", "Apple AAC high fidelity", "🎧"),
            new("flac", "FLAC", "Convert to FLAC", "Lossless compressed audio", "🎼"),
            new("ogg", "OGG", "Convert to OGG", "Open Vorbis format", "📻"),
            new("aac", "AAC", "Convert to AAC", "Advanced Audio Coding", "⚡"),
            new("opus", "OPUS", "Convert to Opus", "Efficient speech and music audio")
        };

        return list.FindAll(t => !string.Equals(t.Id, currentExt, StringComparison.OrdinalIgnoreCase));
    }

    private static List<WheelTarget> GetPdfConversions()
    {
        return new List<WheelTarget>
        {
            new("docx", "WORD", "Convert PDF to Word", "Editable text, with offline Arabic/English OCR for scanned pages. Complex layout and graphics are not preserved.", ext:"docx"),
            new("html", "HTML", "Export PDF text to HTML", "Editable, escaped text with page breaks; scanned pages use local OCR"),
            new("rtf", "RTF", "Export PDF text to RTF", "Editable text for Word and other RTF readers; layout is rebuilt"),
            new("webp", "WEBP", "Export pages to WebP", "One WebP image per page, in a new folder"),
            new("tiff", "TIFF", "Export pages to TIFF", "One TIFF image per page, in a new folder"),
            new("jpg", "JPG", "Export Pages to JPG", "Page images at 150 DPI", "📷"),
            new("png", "PNG", "Export Pages to PNG", "Lossless page renders", "🖼️"),
            new("txt", "TXT", "Extract Plain Text", "Extract all text words", "📝"),
            new("md", "MD", "Convert to Markdown", "Markdown document format", "📄")
        };
    }

    private static List<WheelTarget> GetDocumentConversions(string currentExt)
    {
        if(currentExt=="docx")return GetWordConversions();
        return new List<WheelTarget>
        {
            new("pdf", "PDF", "Convert to PDF", "Standard document format", "📄"),
            new("txt", "TXT", "Convert to Text", "Plain text export", "📝"),
            new("html", "HTML", "Convert to HTML", "Web page markup", "🌐")
        };
    }

    private static List<WheelTarget> GetArchiveConversions(string currentExt)
    {
        return new List<WheelTarget>
        {
            new("extract", "EXTRACT", "Extract Archive", "Unpack contents to folder", "📦", isTool: true),
            new("zip", "ZIP", "Convert to ZIP", "Universal ZIP compression", "🗜️")
        };
    }

    private static List<WheelTarget> GetFileTools(FileCategory category, string ext)
    {
        if (category == FileCategory.Image)
        {
            return new List<WheelTarget>
            {
                new("compress", "COMPRESS", "Compress Image", "Reduce size while preserving quality", "🗜️", isTool: true),
                new("metadata", "METADATA", "Remove Metadata", "Strip EXIF, camera and location tags", "🏷️", isTool: true),
                new("cropImage", "CROP", "Crop Image", "Draw and move your own crop region", "✂️", isTool: true),
                new("resize50", "SCALE 50%", "Resize Image", "Halve dimensions for quick sharing", "📐", isTool: true),
                new("editImage", "B&W FILTER", "Black & White Filter", "Convert to grayscale aesthetic", "🌓", isTool: true),
                new("createPDF", "CREATE PDF", "Create a PDF", "Save image as single-page document", "📄", isTool: true)
                ,new("scanPDF","SCAN PDF","Scan & searchable PDF","Clean document photos into one PDF with optional offline Arabic/English text recognition",isTool:true)
                ,new("rotateImage", "ROTATE", "Rotate 90°", "Rotate image clockwise", "↻", isTool: true)
                ,new("flipImage", "FLIP", "Flip Horizontally", "Mirror image", "↔", isTool: true)
            };
        }
        else if (category == FileCategory.Video)
        {
            return new List<WheelTarget>
            {
                new("compressVideo", "COMPRESS", "Compress video", "Choose quality and resolution for an MP4 copy", isTool: true),
                new("resizeVideo", "RESIZE", "Resize video", "Choose maximum height; preserve aspect ratio, never upscale", isTool: true),
                new("muteVideo", "MUTE", "Remove Audio", "Save silent copy of video", "🔇", isTool: true),
                new("videoSnapshots", "SNAPSHOT", "Export a frame", "Choose the time for a PNG still", isTool: true),
                new("changeVideoSpeed", "SPEED", "Change playback speed", "Choose 0.5× to 4× speed with matching audio", "⏩", isTool: true),
                new("trimVideo","TRIM","Trim video","Choose start and end times",isTool:true),
                new("rotateVideo","ROTATE","Rotate video 90°","Clockwise rotation, saved as MP4",isTool:true),
                new("flipVideo","MIRROR","Mirror video","Flip picture horizontally while keeping sound",isTool:true),
                new("flipVerticalVideo","FLIP VERTICAL","Flip video vertically","Turn the picture upside down while keeping sound",isTool:true),
                new("grayscaleVideo","MONOCHROME","Black-and-white video","Create a monochrome MP4 copy",isTool:true),
                new("contactSheet","CONTACT SHEET","Create contact sheet","Nine frames in one PNG overview",isTool:true),
                new("reverseVideo","REVERSE","Reverse short clip","Reverse picture and sound; max 30 s / 1080p",isTool:true),
                new("removeMetadata", "METADATA", "Remove Metadata", "Re-encode a clean MP4 without source metadata", isTool: true)
            };
        }
        else if (category == FileCategory.Audio)
        {
            return new List<WheelTarget>
            {
                new("normalizeAudio", "NORMALIZE", "Normalize Volume", "Boost volume and level peaks", "🔊", isTool: true),
                new("monoAudio", "MONO", "Convert to mono", "One-channel WAV copy", isTool: true),
                new("trimAudio", "TRIM", "Trim audio", "Choose start and end times; save a WAV copy", isTool: true),
                new("compressAudio", "COMPRESS", "Compress audio", "Choose MP3 bitrate; size depends on the source", isTool: true),
                new("changeAudioSpeed", "SPEED", "Change audio speed", "0.5× to 4× tempo while preserving pitch; WAV output", isTool: true),
                new("fadeAudio", "FADE", "Fade audio in and out", "Choose the length of both fades; WAV output", isTool: true),
                new("reverseAudio", "REVERSE", "Reverse audio", "Reverse clips up to five minutes; WAV output", isTool: true)
            };
        }
        else if (category == FileCategory.Pdf)
        {
            return new List<WheelTarget>
            {
                new("compress", "COMPRESS", "Compress PDF", "Reduce document file size", "🗜️", isTool: true),
                new("cropPDF","CROP","Crop PDF margins","Draw a region on a preview; apply to all pages. Hidden content remains; not redaction.",isTool:true),
                new("scanPDF","SCAN PDF","Scan & searchable PDF","Clean and straighten pages; optionally recognize searchable text. Review OCR results.",isTool:true),
                new("splitPDF", "SPLIT", "Split Pages", "Save every page as separate PDF", "📑", isTool: true),
                new("metadata", "METADATA", "Remove Metadata", "Strip author and editor tags", "🏷️", isTool: true)
                ,new("rotatePDF", "ROTATE", "Rotate Pages 90°", "Rotate all pages clockwise", "↻", isTool: true)
                ,new("reversePDF", "REVERSE", "Reverse Page Order", "Last page first", "⇄", isTool: true)
                ,new("pagesPDF", "PAGES", "Extract / Reorder Pages", "Choose page numbers and ranges", "☷", isTool: true)
            };
        }

        if(ext.TrimStart('.').Equals("docx",StringComparison.OrdinalIgnoreCase))return GetWordTools();
        if(category is FileCategory.Spreadsheet or FileCategory.Presentation)return GetOfficeTools(category);
        return new List<WheelTarget>
        {
            new("compress", "COMPRESS", "Compress to ZIP", "Archive file", "🗜️", isTool: true),
            new("extract", "EXTRACT", "Extract Archive", "Unpack contents", "📦", isTool: true)
        };
    }

    public static List<WheelTarget> GetFileActions()
    {
        return new List<WheelTarget>
        {
            new("float", "FLOAT", "Float on Shelf", "Keep file handy on screen edge", "📌", isAction: true),
            new("copyPath", "COPY PATH", "Copy Full Path", "Copy path to clipboard", "📋", isAction: true),
            new("terminal", "TERMINAL", "Open in Terminal", "Open folder in PowerShell", "💻", isAction: true),
            new("explorer", "EXPLORER", "Show in Folder", "Highlight file in File Explorer", "📂", isAction: true),
            new("copy", "COPY", "Copy File", "Ready to paste in any folder", "📄", isAction: true)
        };
    }
    private static List<WheelTarget> GetOfficeConversions(FileCategory category)=>category==FileCategory.Spreadsheet?
        new()
        {
            new("officePDF","PDF","Export workbook layout to PDF","Preserve Excel print layout using installed desktop Excel",ext:"pdf"),
            new("pdf","DATA PDF","Export workbook data to PDF","Office-free table images; original formatting and charts are not preserved"),
            new("sheetsCSV","CSV SHEETS","Export sheets as CSV","One UTF-8 CSV per visible sheet; stored values, no Office required",ext:"csv"),
            new("sheetsTSV","TSV SHEETS","Export sheets as TSV","Tab-separated values per visible sheet, no Office required",ext:"tsv")
        }:
        new()
        {
            new("pdf","PDF","Export presentation to PDF","Uses installed PowerPoint"),
            new("slidesPNG","PNG SLIDES","Export slides as PNG","1920-pixel slide images in one folder",ext:"png"),
            new("slidesJPG","JPG SLIDES","Export slides as JPG","1920-pixel slide images in one folder",ext:"jpg"),
            new("notesPDF","NOTES PDF","Export PDF with speaker notes","One notes page per slide using installed PowerPoint",ext:"pdf"),
            new("handoutPDF","HANDOUT PDF","Create four-slide handout","Four slides per PDF page using installed PowerPoint",ext:"pdf")
        };
    private static List<WheelTarget> GetOfficeTools(FileCategory category)=>category==FileCategory.Spreadsheet?
        new()
        {
            new("workbookSummary","SUMMARY","Inspect workbook","Visible sheet names, dimensions and formula counts as text",isTool:true),
            new("officeImages","GET IMAGES","Extract workbook images","Copy embedded raster images to a folder",isTool:true),
            CleanOfficeProperties()
        }:
        new()
        {
            new("presentationText","GET TEXT","Extract slide text and notes","Read in presentation order; no Office required",isTool:true),
            new("presentationSummary","SUMMARY","Inspect presentation","Count slides, notes parts and embedded images",isTool:true),
            new("officeImages","GET IMAGES","Extract presentation images","Copy embedded raster images to a folder",isTool:true),
            CleanOfficeProperties()
        };
    private static WheelTarget CleanOfficeProperties()=>new("cleanOfficeProperties","PROPERTIES","Clear document properties","New copy without standard author/company/date/custom properties. Comments and document content remain.",isTool:true);
    private static List<WheelTarget> GetWordConversions()=>new()
    {
        new("wordPDF","PDF","Export Word layout to PDF","Microsoft Word preserves its layout when available; otherwise a basic offline body-content PDF is created",ext:"pdf"),
        new("wordText","TXT","Export Word body to text","Body paragraphs and table text; no page layout, headers or comments",ext:"txt"),
        new("wordHtml","HTML","Export Word body to HTML","Escaped text paragraphs; no original styling or linked resources",ext:"html")
    };
    private static List<WheelTarget> GetWordTools()=>new()
    {
        new("documentSummary","SUMMARY","Inspect Word document","Body word/paragraph, table and embedded image counts",isTool:true),
        new("officeImages","GET IMAGES","Extract Word images","Copy embedded raster images; no Office required",isTool:true),
        CleanOfficeProperties()
    };
}

