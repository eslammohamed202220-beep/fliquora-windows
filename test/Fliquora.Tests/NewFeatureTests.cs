using System.IO;
using System.IO.Compression;
using ImageMagick;
using Fliquora.Core.Converters;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;

public sealed class NewFeatureTests : IDisposable
{
    private readonly string _root=Path.Combine(Path.GetTempPath(),"FliquoraFeatures_"+Guid.NewGuid().ToString("N"));
    public NewFeatureTests()=>Directory.CreateDirectory(_root);
    public void Dispose(){if(Directory.Exists(_root))Directory.Delete(_root,true);}
    [Fact]
    public async Task Mixed_Selection_Produces_One_Zip_With_Duplicate_Names_And_Empty_Folders()
    {
        Directory.CreateDirectory(Path.Combine(_root,"nested","empty"));Directory.CreateDirectory(Path.Combine(_root,"other"));
        var a=Path.Combine(_root,"same.txt");var b=Path.Combine(_root,"other","same.txt");var c=Path.Combine(_root,"photo.png");
        File.WriteAllText(a,"one");File.WriteAllText(b,"two");File.WriteAllBytes(c,new byte[]{1,2,3});
        var jobs=await new JobQueueService().EnqueueBatchAsync(new[]{a,b,c,Path.Combine(_root,"nested")},new("zip","ZIP","Create ZIP"));
        var job=Assert.Single(jobs);Assert.Equal(JobStatus.Completed,job.Status);
        using var archive=ZipFile.OpenRead(job.OutputPath);
        Assert.Contains(archive.Entries,e=>e.FullName=="nested/empty/");
        Assert.Equal(new[]{"same.txt","same 2.txt"},archive.Entries.Where(e=>e.FullName.EndsWith(".txt")).Select(e=>e.FullName));
        Assert.Equal("one",File.ReadAllText(a));Assert.Equal("two",File.ReadAllText(b));
    }
    [Theory]
    [InlineData("../outside.txt")][InlineData("sub/../../outside.txt")][InlineData("file:stream")]
    public async Task Unsafe_Zip_Leaves_No_Extracted_Partial_Output(string entry)
    {
        string file=Path.Combine(_root,"unsafe.zip");
        using(var zip=ZipFile.Open(file,ZipArchiveMode.Create)){using var writer=new StreamWriter(zip.CreateEntry(entry).Open());writer.Write("bad");}
        var result=await new ArchiveConverter().ExecuteAsync(new(){SourceFilePath=file,Target=new("extract","EXTRACT","Extract",isTool:true)},default,null);
        Assert.False(result.Success);Assert.Empty(Directory.GetDirectories(_root));Assert.Single(Directory.GetFiles(_root));
    }
    [Fact]
    public async Task Manual_Crop_Uses_Selected_Region_Rather_Than_Center()
    {
        string file=Path.Combine(_root,"halves.png");
        using(var image=new MagickImage(MagickColors.Red,100,80))
        {using var right=new MagickImage(MagickColors.Blue,50,80);image.Composite(right,50,0,CompositeOperator.Over);image.Write(file);}
        var target=new WheelTarget("cropImage","CROP","Crop",isTool:true){CropLeft=.5,CropTop=.25,CropWidth=.5,CropHeight=.5};
        var result=await new ImageConverter().ExecuteAsync(new(){SourceFilePath=file,Target=target},default,null);
        Assert.True(result.Success,result.Message);using var crop=new MagickImage(result.OutputPath);
        Assert.Equal(50u,crop.Width);Assert.Equal(40u,crop.Height);Assert.Equal(MagickColors.Blue,crop.GetPixels().GetPixel(10,10).ToColor());
        using var original=new MagickImage(file);Assert.Equal(100u,original.Width);
    }
    [Fact]
    public void Invalid_Crop_And_External_Office_Content_Are_Rejected()
    {
        Assert.Throws<ArgumentException>(()=>ImageCrop.Pixels(100,100,new(){CropLeft=double.NaN,CropTop=0,CropWidth=.5,CropHeight=.5}));
        string file=Path.Combine(_root,"external.xlsx");
        using(var zip=ZipFile.Open(file,ZipArchiveMode.Create)){using var writer=new StreamWriter(zip.CreateEntry("_rels/.rels").Open());writer.Write("<Relationships><Relationship TargetMode=\"External\" Target=\"https://example.com\"/></Relationships>");}
        Assert.Throws<InvalidDataException>(()=>OfficeConverter.ValidateDocument(file));
    }
    [Fact]
    public void Mixed_Files_Offer_Zip_In_Both_Wheels()
    {
        foreach(var mode in new[]{WheelType.Conversions,WheelType.Tools})
            Assert.Contains(FliquoraCatalog.GetTargets(new[]{"photo.png","work.xlsx","clip.mp4"},mode),t=>t.Id=="zip");
    }
}
