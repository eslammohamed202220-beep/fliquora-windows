using System.IO;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;

namespace Fliquora.Tests;

public sealed class MediaWorkflowTests : IDisposable
{
    private readonly string _root=Path.Combine(Path.GetTempPath(),"FliquoraMedia_"+Guid.NewGuid().ToString("N"));
    public MediaWorkflowTests()=>Directory.CreateDirectory(_root);
    public void Dispose(){if(Directory.Exists(_root))Directory.Delete(_root,true);}
    private async Task<string> Video()
    {
        Assert.True(MediaConverter.Available,"Run Installer/Prepare-Media.ps1 and set FLIQUORA_MEDIA_TOOLS to the tools directory.");
        string file=Path.Combine(_root,"video.mp4");
        var result=await LocalProcess.RunAsync(MediaConverter.GetFFmpegPath()!,new[]{"-v","error","-f","lavfi","-i","testsrc2=size=160x120:rate=12","-f","lavfi","-i","sine=frequency=440:sample_rate=44100","-t","2","-c:v","libx264","-c:a","aac","-threads","1",file},default);
        Assert.True(result.ExitCode==0,result.Error);return file;
    }
    [Theory]
    [InlineData("mp4")][InlineData("mov")][InlineData("mkv")][InlineData("webm")][InlineData("avi")][InlineData("gif")]
    [InlineData("mp3")][InlineData("wav")][InlineData("flac")][InlineData("m4a")][InlineData("aac")][InlineData("ogg")][InlineData("opus")]
    public async Task Every_Advertised_Output_Is_Real_Decodable_Media(string format)
    {
        string source=await Video();byte[] original=File.ReadAllBytes(source);
        var result=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new(format,format,format)},default,null);
        Assert.True(result.Success,result.Message);Assert.NotEqual(source,result.OutputPath);
        var info=await MediaConverter.ProbeAsync(result.OutputPath,default);
        Assert.True(info.Duration>1.5);Assert.True(info.HasVideo||info.HasAudio);Assert.Equal(original,File.ReadAllBytes(source));
        string roundTripFormat=info.HasVideo?"mp4":"wav";
        var roundTrip=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=result.OutputPath,Target=new(roundTripFormat,roundTripFormat,roundTripFormat)},default,null);
        Assert.True(roundTrip.Success,roundTrip.Message);
        var restored=await MediaConverter.ProbeAsync(roundTrip.OutputPath,default);Assert.True(restored.Duration>1.5);
        Assert.DoesNotContain(Directory.GetFiles(_root),p=>Path.GetFileName(p).StartsWith(".fliquora-"));
    }
    [Theory]
    [InlineData("compressVideo")][InlineData("muteVideo")][InlineData("videoSnapshots")][InlineData("changeVideoSpeed")]
    [InlineData("trimVideo")][InlineData("rotateVideo")][InlineData("flipVideo")][InlineData("flipVerticalVideo")][InlineData("resizeVideo")][InlineData("grayscaleVideo")][InlineData("contactSheet")][InlineData("reverseVideo")][InlineData("removeMetadata")]
    public async Task Video_Tools_Produce_The_Expected_Changes(string tool)
    {
        string source=await Video();var target=new WheelTarget(tool,tool,tool,isTool:true){MediaStart=.5,MediaEnd=1.5,PlaybackSpeed=2,VideoMaxHeight=144};
        var progress=new List<double>();
        var result=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=target},default,new InlineProgress(progress));
        Assert.True(result.Success,result.Message);Assert.Equal(1,progress.Last());
        if(tool is "videoSnapshots" or "contactSheet")
        {using var image=new MagickImage(result.OutputPath);Assert.True(image.Width>=160);if(tool=="contactSheet")Assert.True(image.Width>960);return;}
        var info=await MediaConverter.ProbeAsync(result.OutputPath,default);
        Assert.True(info.HasVideo);if(tool=="muteVideo")Assert.False(info.HasAudio);
        if(tool=="rotateVideo"){Assert.Equal(120,info.Width);Assert.Equal(160,info.Height);}
        if(tool is "trimVideo" or "changeVideoSpeed")Assert.InRange(info.Duration,.8,1.4);
    }
    [Fact]
    public async Task Cancellation_And_Bad_Media_Preserve_Originals_And_Clean_Staging()
    {
        string source=await Video();using var cancellation=new CancellationTokenSource();cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("mkv","MKV","MKV")},cancellation.Token,null));
        string bad=Path.Combine(_root,"broken.mp4");File.WriteAllText(bad,"not media");
        var result=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=bad,Target=new("mp3","MP3","MP3")},default,null);
        Assert.False(result.Success);Assert.Equal(2,Directory.GetFiles(_root).Length);
    }
    [Theory][InlineData("monoAudio")][InlineData("normalizeAudio")][InlineData("trimAudio")][InlineData("changeAudioSpeed")][InlineData("compressAudio")][InlineData("fadeAudio")][InlineData("reverseAudio")]
    public async Task Audio_Tools_Create_Usable_Wav(string tool)
    {
        string video=await Video();var converter=new MediaConverter();
        var audio=await converter.ExecuteAsync(new(){SourceFilePath=video,Target=new("mp3","MP3","MP3")},default,null);Assert.True(audio.Success,audio.Message);
        byte[] original=File.ReadAllBytes(audio.OutputPath);
        var result=await converter.ExecuteAsync(new(){SourceFilePath=audio.OutputPath,Target=new(tool,tool,tool,isTool:true){MediaStart=.5,MediaEnd=1.5,PlaybackSpeed=4,AudioFadeSeconds=.4,AudioBitrate=64}},default,null);
        Assert.True(result.Success,result.Message);var info=await MediaConverter.ProbeAsync(result.OutputPath,default);Assert.True(info.HasAudio);Assert.False(info.HasVideo);
        Assert.Equal(original,File.ReadAllBytes(audio.OutputPath));
        if(tool=="trimAudio")Assert.InRange(info.Duration,.95,1.05);
        if(tool=="changeAudioSpeed")Assert.InRange(info.Duration,.4,.65);
        if(tool=="compressAudio"){Assert.EndsWith(".mp3",result.OutputPath);Assert.True(new FileInfo(result.OutputPath).Length<original.Length);}
        if(tool=="fadeAudio")
        {
            var samples=Samples(result.OutputPath);
            double Energy(int start,int count)=>samples.Skip(start).Take(count).Average(v=>(double)v*v);
            Assert.True(Energy(0,2205)<Energy(22050,2205)*.1,"Fade-in must reduce the first 50 ms relative to the middle.");
            Assert.True(Energy(samples.Length-2205,2205)<Energy(22050,2205)*.1,"Fade-out must reduce the last 50 ms.");
        }
    }
    [Fact]
    public async Task Cancelling_A_Running_Encode_Removes_Its_Partial_Output()
    {
        string source=await Video();using var cancellation=new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("webm","WEBM","WebM")},cancellation.Token,new CancelProgress(cancellation)));
        Assert.Single(Directory.GetFiles(_root));
    }
    private sealed class CancelProgress(CancellationTokenSource cancellation):IProgress<double>{public void Report(double value){if(value<1)cancellation.Cancel();}}
    [Theory][InlineData(2.5)][InlineData(3)][InlineData(4)]
    public async Task Fast_Playback_Keeps_Audio_And_Video_And_Reduces_Duration(double speed)
    {
        string source=await Video();byte[] original=File.ReadAllBytes(source);
        var result=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("changeVideoSpeed","SPEED","Speed",isTool:true){PlaybackSpeed=speed}},default,null);
        Assert.True(result.Success,result.Message);var info=await MediaConverter.ProbeAsync(result.OutputPath,default);
        Assert.True(info.HasAudio&&info.HasVideo);Assert.InRange(info.Duration,2/speed-.15,2/speed+.25);Assert.Equal(original,File.ReadAllBytes(source));
    }
    private sealed class InlineProgress(List<double> values):IProgress<double>{public void Report(double value)=>values.Add(value);}

    private static short[] Samples(string wav)
    {
        using var reader=new BinaryReader(File.OpenRead(wav));reader.ReadBytes(12);
        while(reader.BaseStream.Position+8<=reader.BaseStream.Length)
        {
            string chunk=new string(reader.ReadChars(4));int length=reader.ReadInt32();
            if(chunk=="data"){var samples=new short[length/2];for(int i=0;i<samples.Length;i++)samples[i]=reader.ReadInt16();return samples;}
            reader.BaseStream.Seek(length+(length%2),SeekOrigin.Current);
        }
        throw new InvalidDataException("WAV data missing.");
    }
    [Fact]
    public async Task Audio_Reverse_Reverses_Samples_And_Invalid_Parameters_Leave_No_Output()
    {
        string video=await Video();var converter=new MediaConverter();
        var audio=await converter.ExecuteAsync(new(){SourceFilePath=video,Target=new("wav","WAV","WAV")},default,null);Assert.True(audio.Success,audio.Message);
        var reverse=await converter.ExecuteAsync(new(){SourceFilePath=audio.OutputPath,Target=new("reverseAudio","REVERSE","Reverse",isTool:true)},default,null);
        Assert.True(reverse.Success,reverse.Message);Assert.Equal(Samples(audio.OutputPath).Reverse(),Samples(reverse.OutputPath));
        int count=Directory.GetFiles(_root).Length;
        foreach(var target in new[]{new WheelTarget("changeAudioSpeed","","",isTool:true){PlaybackSpeed=double.NaN},new("fadeAudio","","",isTool:true){AudioFadeSeconds=10},new("trimAudio","","",isTool:true){MediaStart=1,MediaEnd=.5},new("compressAudio","","",isTool:true){AudioBitrate=0}})
        {var result=await converter.ExecuteAsync(new(){SourceFilePath=audio.OutputPath,Target=target},default,null);Assert.False(result.Success);Assert.Equal(count,Directory.GetFiles(_root).Length);}
    }
    [Fact]
    public async Task Resize_Changes_Dimensions_And_Media_Catalog_Contains_Real_Batch_Operations()
    {
        string source=Path.Combine(_root,"large.mp4");
        var created=await LocalProcess.RunAsync(MediaConverter.GetFFmpegPath()!,new[]{"-v","error","-f","lavfi","-i","testsrc2=size=320x240:rate=12","-t","1","-c:v","libx264","-threads","1",source},default);Assert.Equal(0,created.ExitCode);
        var result=await new MediaConverter().ExecuteAsync(new(){SourceFilePath=source,Target=new("resizeVideo","RESIZE","Resize",isTool:true){VideoMaxHeight=144}},default,null);
        Assert.True(result.Success,result.Message);var info=await MediaConverter.ProbeAsync(result.OutputPath,default);Assert.Equal(192,info.Width);Assert.Equal(144,info.Height);
        var batch=Fliquora.Core.Services.FliquoraCatalog.GetTargets(new[]{"one.mp3","two.wav"},WheelType.Conversions);Assert.Contains(batch,t=>t.Id=="opus");
        var tools=Fliquora.Core.Services.FliquoraCatalog.GetTargets(new[]{"one.mp3"},WheelType.Tools);foreach(string id in new[]{"trimAudio","compressAudio","changeAudioSpeed","fadeAudio","reverseAudio"})Assert.Contains(tools,t=>t.Id==id);
    }
}
