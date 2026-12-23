using System;

namespace Fliquora.Core.Models;

public enum JobStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    Cancelled
}

public class ConversionJob
{
    public string JobId { get; set; } = Guid.NewGuid().ToString("N");
    public string? RetryOfJobId { get; set; }
    public string SourceFilePath { get; set; } = string.Empty;
    public string? OutputDirectory { get; set; }
    public IReadOnlyList<string> SourceFilePaths { get; set; } = Array.Empty<string>();
    public WheelTarget Target { get; set; } = new();
    public JobStatus Status { get; set; } = JobStatus.Pending;
    public double Progress { get; set; } // 0.0 to 1.0
    public string OutputPath { get; set; } = string.Empty;
    public string ErrorMessage { get; set; } = string.Empty;
    public string WarningMessage { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public string SourceFileName => System.IO.Path.GetFileName(SourceFilePath);
    public string OutputFileName => string.IsNullOrEmpty(OutputPath) ? string.Empty : System.IO.Path.GetFileName(OutputPath);
}
