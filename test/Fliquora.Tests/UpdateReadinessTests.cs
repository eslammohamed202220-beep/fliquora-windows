using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class UpdateReadinessTests
{
    [Theory]
    [InlineData(false, false, false, null)]
    [InlineData(true, false, false, "conversions")]
    [InlineData(false, true, false, "preferences")]
    [InlineData(false, false, true, "editing")]
    [InlineData(true, true, false, "preferences")]
    [InlineData(true, false, true, "editing")]
    public void Only_Idle_Work_Without_Unsaved_Dialogs_Allows_Update(bool work, bool preferences, bool editing, string? reason)
    {
        string? result = UpdateReadiness.GetBlockReason(work, preferences, editing);
        if (reason == null) Assert.Null(result);
        else Assert.Contains(reason, result);
    }

    [Fact]
    public async Task Installer_Status_Query_Returns_Exact_Reason_Without_Opening_The_Wheel_And_Then_Reports_Idle()
    {
        string scope = Guid.NewGuid().ToString("N");
        using var service = new SingleInstanceService(scope);
        int forwarded = 0;
        string? blocked = "Save your changes — إعدادات غير محفوظة";
        Assert.True(service.Start(Array.Empty<string>(), _ => Interlocked.Increment(ref forwarded), () => blocked));
        async Task<string?> Query()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var pipe = new NamedPipeClientStream(".", "Fliquora.Windows." + scope, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(deadline.Token);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, leaveOpen: true);
            await writer.WriteLineAsync("[\"--update-status\"]".AsMemory(), deadline.Token);
            string? response = await reader.ReadLineAsync(deadline.Token);
            Assert.NotNull(response);
            return JsonSerializer.Deserialize<string>(response);
        }
        Assert.Equal(blocked, await Query());
        blocked = null;
        Assert.Null(await Query());
        Assert.Equal(0, forwarded);
        using var second = new SingleInstanceService(scope);
        Assert.False(second.Start(new[] { "--shutdown-if-idle" }, _ => { }));
        var limit = DateTime.UtcNow.AddSeconds(2);
        while (Volatile.Read(ref forwarded) == 0 && DateTime.UtcNow < limit) await Task.Delay(10);
        Assert.Equal(1, forwarded);
    }
}
