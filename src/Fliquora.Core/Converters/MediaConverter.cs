using System.Globalization;
using System.IO;
using System.Text.Json;
using Fliquora.Core.Models;

namespace Fliquora.Core.Converters;

public sealed record MediaInfo(double Duration,bool HasVideo,bool HasAudio,int Width,int Height);
public sealed class MediaConverter : IFileConverter
{
    private static readonly HashSet<string> VideoInputs=new(StringComparer.OrdinalIgnoreCase){".mp4",".mov",".mkv",".avi",".wmv",".webm",".m4v",".gif"};
    private static readonly HashSet<string> AudioInputs=new(StringComparer.OrdinalIgnoreCase){".mp3",".wav",".flac",".m4a",".aac",".ogg",".opus",".wma",".aiff"};
    private static readonly HashSet<string> VideoOutputs=new(){"mp4","mov","mkv","webm","avi","gif"};
    private static readonly HashSet<string> AudioOutputs=new(){"mp3","wav","flac","m4a","aac","ogg","opus"};
    private static readonly HashSet<string> VideoTools=new(){"compressVideo","resizeVideo","muteVideo","videoSnapshots","changeVideoSpeed","trimVideo","rotateVideo","flipVideo","flipVerticalVideo","reverseVideo","grayscaleVideo","contactSheet","removeMetadata"};
    private static readonly HashSet<string> AudioTools=new(){"normalizeAudio","monoAudio","trimAudio","changeAudioSpeed","compressAudio","fadeAudio","reverseAudio"};
    public static string? ToolPath(string name)
    {
        var folders=new[]{Environment.GetEnvironmentVariable("FLIQUORA_MEDIA_TOOLS"),Path.Combine(AppContext.BaseDirectory,"tools")}
            .Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator));
        foreach(string? folder in folders)try{if(!string.IsNullOrWhiteSpace(folder)){string file=Path.Combine(folder.Trim(),name+".exe");if(File.Exists(file))return file;}}catch{}
        return null;
    }
    public static string? GetFFmpegPath()=>ToolPath("ffmpeg");
    public static bool Available=>ToolPath("ffmpeg")!=null&&ToolPath("ffprobe")!=null;
    public static bool IsVideo(string path)=>VideoInputs.Contains(Path.GetExtension(path));
    public static bool IsAudio(string path)=>AudioInputs.Contains(Path.GetExtension(path));
    internal static string InputFormat(string path)=>Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp4" or ".mov" or ".m4v" or ".m4a"=>"mov", ".mkv" or ".webm"=>"matroska", ".avi"=>"avi", ".wmv" or ".wma"=>"asf",
        ".gif"=>"gif", ".mp3"=>"mp3", ".wav"=>"wav", ".flac"=>"flac", ".ogg" or ".opus"=>"ogg", ".aac"=>"aac", ".aiff"=>"aiff",
        _=>throw new NotSupportedException("Unsupported media container.")
    };
    public bool CanHandle(string source,WheelTarget target)=>Available&&
        (target.IsTool?(IsVideo(source)&&VideoTools.Contains(target.Id)||IsAudio(source)&&AudioTools.Contains(target.Id)):
        (IsVideo(source)&&(VideoOutputs.Contains(target.Extension)||AudioOutputs.Contains(target.Extension))||IsAudio(source)&&AudioOutputs.Contains(target.Extension)));

    public static async Task<MediaInfo> ProbeAsync(string path,CancellationToken ct)
    {
        var result=await LocalProcess.RunAsync(ToolPath("ffprobe")??throw new FileNotFoundException("FFprobe is not installed."),
            new[]{"-v","error","-protocol_whitelist","file,pipe","-f",InputFormat(path),"-show_entries","format=duration:stream=codec_type,width,height,duration","-of","json",path},ct,TimeSpan.FromSeconds(30));
        if(result.ExitCode!=0)throw new InvalidDataException("This media file could not be read. "+result.Error);
        using var json=JsonDocument.Parse(result.Output);var streams=json.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        var video=streams.FirstOrDefault(s=>s.GetProperty("codec_type").GetString()=="video");
        double duration=0;
        if(json.RootElement.TryGetProperty("format",out var format)&&format.TryGetProperty("duration",out var seconds))double.TryParse(seconds.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out duration);
        if(duration<=0)foreach(var stream in streams)if(stream.TryGetProperty("duration",out var value)&&double.TryParse(value.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var d))duration=Math.Max(duration,d);
        bool hasVideo=video.ValueKind!=JsonValueKind.Undefined;
        return new MediaInfo(duration,hasVideo,streams.Any(s=>s.GetProperty("codec_type").GetString()=="audio"),hasVideo&&video.TryGetProperty("width",out var w)?w.GetInt32():0,hasVideo&&video.TryGetProperty("height",out var h)?h.GetInt32():0);
    }
    public async Task<ConversionResult> ExecuteAsync(ConversionJob job,CancellationToken ct,IProgress<double>? progress)
    {
        using var output=new GeneratedOutput();
        try
        {
            if(!CanHandle(job.SourceFilePath,job.Target))throw new NotSupportedException("This media operation needs the packaged FFmpeg and FFprobe tools.");
            var info=await ProbeAsync(job.SourceFilePath,ct);var target=job.Target;
            bool audio=(!target.IsTool&&AudioOutputs.Contains(target.Extension))||AudioTools.Contains(target.Id);
            bool still=target.Id is "videoSnapshots" or "contactSheet";
            if(audio&&!info.HasAudio)throw new InvalidDataException("This file has no audio track to extract.");
            if(!audio&&!info.HasVideo)throw new InvalidDataException("This file has no video track.");
            string extension=target.IsTool?(still?"png":target.Id=="compressAudio"?"mp3":audio?"wav":"mp4"):target.Extension;
            string directory=job.OutputDirectory??Path.GetDirectoryName(job.SourceFilePath)!;
            string staging=output.File(directory,Path.GetFileNameWithoutExtension(job.SourceFilePath)+(target.IsTool?" "+target.Id:""),extension);
            var args=new List<string>{"-hide_banner","-nostdin","-v","error","-n","-protocol_whitelist","file,pipe"};
            double duration=info.Duration;
            if(target.Id=="videoSnapshots")args.AddRange(new[]{"-ss",Number(Math.Clamp(target.MediaStart,0,Math.Max(0,info.Duration-.1)))});
            if(target.Id is "trimVideo" or "trimAudio")
            {
                double end=target.MediaEnd??info.Duration;
                if(!double.IsFinite(target.MediaStart)||!double.IsFinite(end)||target.MediaStart<0||end<=target.MediaStart||end>info.Duration+.05)throw new ArgumentException("Choose a valid start/end range inside the media file.");
                args.AddRange(new[]{"-ss",Number(target.MediaStart)});duration=end-target.MediaStart;
            }
            // Force the expected media container; never autodetect script/playlist demuxers.
            args.AddRange(new[]{"-f",InputFormat(job.SourceFilePath),"-i",job.SourceFilePath});
            if(target.Id is "trimVideo" or "trimAudio")args.AddRange(new[]{"-t",Number(duration)});
            args.AddRange(new[]{"-map_metadata","-1","-map_chapters","-1"});
            var filters=new List<string>();
            if(audio)
            {
                args.AddRange(new[]{"-map","0:a:0","-vn"});
                if(target.Id=="normalizeAudio")args.AddRange(new[]{"-af","loudnorm=I=-16:TP=-1.5:LRA=11"});
                if(target.Id=="monoAudio")args.AddRange(new[]{"-ac","1"});
                if(target.Id=="changeAudioSpeed")
                {
                    args.AddRange(new[]{"-af",TempoFilter(target.PlaybackSpeed)});
                    duration/=target.PlaybackSpeed;
                }
                if(target.Id=="fadeAudio")
                {
                    if(!double.IsFinite(target.AudioFadeSeconds)||target.AudioFadeSeconds<=0||target.AudioFadeSeconds>duration/2)
                        throw new ArgumentException("Each fade must be positive and no longer than half the audio duration.");
                    args.AddRange(new[]{"-af",$"afade=t=in:d={Number(target.AudioFadeSeconds)},afade=t=out:st={Number(duration-target.AudioFadeSeconds)}:d={Number(target.AudioFadeSeconds)}"});
                }
                if(target.Id=="reverseAudio")
                {
                    if(duration<=0||duration>300)throw new ArgumentException("Reverse audio supports clips up to five minutes to keep memory use bounded.");
                    args.AddRange(new[]{"-af","areverse"});
                }
                if(target.Id=="compressAudio"&&target.AudioBitrate is not (64 or 96 or 128 or 192))throw new ArgumentException("Choose an audio bitrate of 64, 96, 128 or 192 kbps.");
                args.AddRange(extension switch
                {
                    "mp3"=>new[]{"-c:a","libmp3lame","-b:a",target.Id=="compressAudio"?target.AudioBitrate.ToString(CultureInfo.InvariantCulture)+"k":"192k"},"wav"=>new[]{"-c:a","pcm_s16le"},"flac"=>new[]{"-c:a","flac"},
                    "m4a" or "aac"=>new[]{"-c:a","aac","-b:a","192k"},"ogg"=>new[]{"-c:a","libvorbis","-q:a","5"},_=>new[]{"-c:a","libopus","-b:a","160k"}
                });
            }
            else if(still)
            {
                args.AddRange(new[]{"-an","-frames:v","1"});
                if(target.Id=="contactSheet")
                {
                    if(info.Duration<=0)throw new InvalidDataException("A duration is needed to build a contact sheet.");
                    filters.Add($"fps={Number(9/info.Duration)},scale=320:-2,tile=3x3:padding=8:margin=8:color=0x171B21");
                }
            }
            else
            {
                args.AddRange(new[]{"-map","0:v:0"});
                bool sound=info.HasAudio&&target.Id!="muteVideo"&&extension!="gif";
                if(sound)args.AddRange(new[]{"-map","0:a:0?"});else args.Add("-an");
                if(target.Id is "compressVideo" or "resizeVideo")
                {
                    int height=Math.Clamp(target.VideoMaxHeight,144,2160);
                    filters.Add($"scale=-2:'trunc(min({height},ih)/2)*2'");
                }
                if(target.Id=="rotateVideo")filters.Add("transpose=1");
                if(target.Id=="flipVideo")filters.Add("hflip");
                if(target.Id=="flipVerticalVideo")filters.Add("vflip");
                if(target.Id=="grayscaleVideo")filters.Add("hue=s=0");
                if(target.Id=="reverseVideo")
                {
                    if(info.Duration<=0||info.Duration>30||info.Width>1920||info.Height>1080)throw new ArgumentException("Reverse supports clips up to 30 seconds and 1920 × 1080 to keep memory use bounded.");
                    filters.Add("reverse");if(sound)args.AddRange(new[]{"-af","areverse"});
                }
                if(target.Id=="changeVideoSpeed")
                {
                    string tempo=TempoFilter(target.PlaybackSpeed);
                    filters.Add("setpts=(PTS-STARTPTS)/"+Number(target.PlaybackSpeed));
                    // Chaining stages no greater than 2 avoids atempo's >2 sample-skipping behavior.
                    if(sound)args.AddRange(new[]{"-af",tempo});
                    duration/=target.PlaybackSpeed;
                }
                if(extension=="gif")filters.Add("fps=12,scale=480:-1:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse");
                else
                {
                    filters.Add("pad=ceil(iw/2)*2:ceil(ih/2)*2");
                    args.AddRange(extension switch
                    {
                        "webm"=>new[]{"-c:v","libvpx-vp9","-crf","32","-b:v","0","-deadline","good","-cpu-used","4","-c:a","libopus"},
                        "avi"=>new[]{"-c:v","mpeg4","-q:v","5","-c:a","libmp3lame"},
                        _=>new[]{"-c:v","libx264","-preset","fast","-crf",(target.Id=="compressVideo"?Math.Clamp(target.VideoCrf,18,40):22).ToString(),"-pix_fmt","yuv420p","-c:a","aac","-b:a","128k"}
                    });
                    if(extension is "mp4" or "mov")args.AddRange(new[]{"-movflags","+faststart"});
                }
            }
            if(filters.Count>0)args.AddRange(new[]{"-vf",string.Join(',',filters)});
            args.AddRange(new[]{"-threads","2","-progress","pipe:1","-nostats",staging});
            var result=await LocalProcess.RunAsync(GetFFmpegPath()!,args,ct,TimeSpan.FromHours(12),line=>
            {
                if(line.StartsWith("out_time_us=")&&double.TryParse(line.AsSpan(12),NumberStyles.Float,CultureInfo.InvariantCulture,out double us)&&duration>0)progress?.Report(Math.Clamp(us/1000000/duration,0,.99));
            });
            ct.ThrowIfCancellationRequested();
            if(result.ExitCode!=0||!File.Exists(staging)||new FileInfo(staging).Length==0)throw new InvalidDataException("FFmpeg could not finish: "+result.Error.Trim());
            string final=output.Commit(ct);progress?.Report(1);return new ConversionResult{Success=true,OutputPath=final};
        }
        catch(OperationCanceledException){throw;}
        catch(Exception ex){return new ConversionResult{Message="Media: "+ex.Message};}
    }
    private static string Number(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
    private static string TempoFilter(double speed)
    {
        if(!double.IsFinite(speed)||speed<.5||speed>4)throw new ArgumentException("Choose speed between 0.5× and 4×.");
        return speed>2?"atempo=2,atempo="+Number(speed/2):"atempo="+Number(speed);
    }
}
