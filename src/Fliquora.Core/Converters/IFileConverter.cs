using System;
using System.Threading;
using System.Threading.Tasks;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

public class ConversionResult
{
    public bool Success { get; set; }
    public string OutputPath { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public interface IFileConverter
{
    bool CanHandle(string sourcePath, WheelTarget target);
    Task<ConversionResult> ExecuteAsync(ConversionJob job, CancellationToken cancellationToken, IProgress<double>? progress);
}
