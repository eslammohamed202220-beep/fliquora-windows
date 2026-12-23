using System.IO;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;

namespace Fliquora.Desktop.Printing;

public sealed class PrintBatchItem
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Path { get; init; } = "";
    public string Name => System.IO.Path.GetFileName(Path);
    public PrintOptions Options { get; set; } = new();
    public string GroupId { get; set; } = "default";
    public string GroupName { get; set; } = "Group 1";
    public int GroupColor { get; set; }
    public PrintInput? Input { get; set; }
    public string Status { get; set; } = "Preparing…";
    public bool Sent { get; set; }
    public bool NeedsReview { get; set; }
    public string? Result { get; set; }
    public string? Error { get; set; }
    public string? Warning { get; set; }
    public string Badge => Options.Booklet ? "Booklet" : Options.PerSide + " per side";
    public string SettingsLabel => Badge + " · " + (Options.Grayscale ? "B&W" : "Color") + " · " + (Options.Sides == "One-sided" ? "1-sided" : "2-sided") + " · " + Options.Copies + (Options.Copies == 1 ? " copy" : " copies");
}

/// <summary>Owns temporary Office exports and read-only prepared files for one print desk.</summary>
public sealed class PrintBatch : IDisposable
{
    private readonly string _temporary = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FliquoraPrintDesk", Guid.NewGuid().ToString("N"));
    private readonly List<FileStream> _officeLocks = new();
    private readonly List<PrintInput> _ownedInputs = new();
    public List<PrintBatchItem> Items { get; } = new();
    private int _nextGroup = 1;
    public PrintBatchItem[] Add(IEnumerable<string> paths, PrintOptions options)
    {
        var additions = paths.Where(path => !Items.Any(i => i.Path.Equals(path, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (additions.Length == 0) return Array.Empty<PrintBatchItem>();
        if (Items.Count + additions.Length > 200) throw new ArgumentException("Use up to 200 files in one queue.");
        int number = Items.Count == 0 ? 1 : ++_nextGroup; string groupId = Guid.NewGuid().ToString("N");
        var added = additions.Select(path => new PrintBatchItem { Path = path, Options = options.Copy(), GroupId = groupId, GroupName = "Group " + number, GroupColor = (number - 1) % 5 }).ToArray();
        foreach (var item in added) item.Options.DocumentLabel = item.Name;
        Items.AddRange(added); return added;
    }
    public static bool Supported(string path) => Fliquora.Core.Services.PrintPlan.Supports(path) || System.IO.Path.GetExtension(path).ToLowerInvariant() is ".docx" or ".pptx" or ".xlsx";
    public void Assign(IEnumerable<PrintBatchItem> selected, PrintOptions settings)
    {
        var items = selected.ToArray(); if (items.Length == 0) throw new ArgumentException("Select files first.");
        if (items.Any(i => i.Sent || i.NeedsReview)) throw new ArgumentException("Reset sent/failed files explicitly before changing them.");
        bool completeGroup=items.Select(i=>i.GroupId).Distinct().Count()==1&&Items.Count(i=>i.GroupId==items[0].GroupId)==items.Length;
        string id = completeGroup?items[0].GroupId:Guid.NewGuid().ToString("N"); int number = completeGroup?0:++_nextGroup;
        foreach (var item in items) { item.Options = settings.Copy(); item.Options.DocumentLabel = item.Name; item.GroupId = id;if(!completeGroup){ item.GroupName = "Group " + number; item.GroupColor = (number - 1) % 5;} }
    }
    public async Task PrepareAsync(PrintBatchItem item, CancellationToken ct)
    {
        try
        {
            if (!Supported(item.Path) || !File.Exists(item.Path)) throw new ArgumentException("Choose PDFs, photos, DOCX, PPTX or XLSX files.");
            if ((File.GetAttributes(item.Path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Choose actual files, not linked files.");
            string source = item.Path;
            string extension = System.IO.Path.GetExtension(source).ToLowerInvariant();
            if (extension is ".docx" or ".pptx" or ".xlsx")
            {
                _officeLocks.Add(new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read));
                string directory = System.IO.Path.Combine(_temporary, item.Id); Directory.CreateDirectory(directory);
                string operation = extension == ".docx" ? "wordPDF" : extension == ".xlsx" ? "officePDF" : "pdf";
                item.Status = "Preparing Office PDF…";
                IFileConverter converter=extension==".docx"&&!OfficeConverter.WordAvailable?new WordPdfConverter():new OfficeConverter();
                var result = await converter.ExecuteAsync(new() { SourceFilePath = source, OutputDirectory = directory, Target = new(operation, "PDF", "Prepare print copy") }, ct, null);
                if (!result.Success) throw new IOException(result.Message + " You can export this file to PDF yourself and add the PDF instead.");
                item.Warning=string.IsNullOrWhiteSpace(result.Message)?null:result.Message;
                source = result.OutputPath;
            }
            item.Input = await Task.Run(() => PrintInput.Open(new[] { source }, ct), ct);
            _ownedInputs.Add(item.Input);
            if (Items.Sum(i => i.Input?.Pages.Count ?? 0) > 1000) throw new ArgumentException("Limit the queue to 1,000 source pages. Remove this file or split the queue.");
            item.Error = null; item.Status = "Ready · " + item.Input.Pages.Count + (item.Input.Pages.Count == 1 ? " page" : " pages")+(item.Warning!=null?" · review layout":"");
        }
        catch (OperationCanceledException) { item.Status = "Preparation cancelled"; throw; }
        catch (Exception ex) { item.Error = ex.Message; item.Status = "Needs attention"; }
    }
    public async Task SendAsync(string printer, string paper, string? pdfFolder, IProgress<string>? progress, CancellationToken ct)
    {
        var remaining = Items.Where(i => !i.Sent).ToArray();
        if (remaining.Length == 0) throw new ArgumentException("All files have already been sent. Reset them explicitly to print again.");
        if (remaining.Any(i => i.Input == null || i.Error != null || i.NeedsReview)) throw new ArgumentException("Fix or remove files needing attention before printing. No files have been sent in this attempt.");
        var jobs = remaining.Select(item => (Item: item, Options: item.Options.Copy())).ToArray();
        var devices = await Task.Run(PrintService.Printers, ct); ct.ThrowIfCancellationRequested();
        var device = devices.FirstOrDefault(p => p.Name == printer) ?? throw new IOException("Choose an available printer.");
        if (printer == "Microsoft Print to PDF" && (pdfFolder == null || !Directory.Exists(pdfFolder))) throw new ArgumentException("Choose an output folder for printed PDF copies.");
        if (device.Papers.All(p => p.PaperName != paper)) throw new ArgumentException("Choose a supported paper size.");
        int totalSides = 0;
        foreach (var job in jobs)
        {
            var validated = job.Options; validated.Printer = printer; validated.Paper = paper; validated.DocumentLabel = job.Item.Name;
            var sides = PrintService.Validate(job.Item.Input!, validated, device);
            totalSides += PrintService.OutputSides(sides.Length, validated);
        }
        if (totalSides > 5000) throw new ArgumentException("Limit the complete queue to 5,000 printed sides.");
        for (int index = 0; index < jobs.Length; index++)
        {
            var item = jobs[index].Item; ct.ThrowIfCancellationRequested();
            var options = jobs[index].Options;
            string? output = null;
            if (printer == "Microsoft Print to PDF")
            {
                if (pdfFolder == null || !Directory.Exists(pdfFolder)) throw new ArgumentException("Choose a folder for the printed PDF copies.");
                output = ImageConverter.GenerateUniquePath(pdfFolder, $"{index + 1:000}-" + System.IO.Path.GetFileNameWithoutExtension(item.Name), "pdf");
            }
            try
            {
                item.Status = "Sending…"; progress?.Report($"{index + 1}/{jobs.Length} · {item.Name}");
                await PrintService.SendAsync(item.Input!, options, progress, ct, output);
                item.Sent = true; item.Result = output; item.Status = "Sent to Windows";
            }
            catch
            {
                item.NeedsReview = true; item.Status = "Check queue before retry";
                throw;
            }
        }
    }
    public void Dispose()
    {
        foreach (var input in _ownedInputs) input.Dispose(); foreach (var stream in _officeLocks) stream.Dispose();
        string boundary = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FliquoraPrintDesk")) + System.IO.Path.DirectorySeparatorChar;
        if (System.IO.Path.GetFullPath(_temporary).StartsWith(boundary, StringComparison.OrdinalIgnoreCase))
            try { if (Directory.Exists(_temporary)) Directory.Delete(_temporary, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
