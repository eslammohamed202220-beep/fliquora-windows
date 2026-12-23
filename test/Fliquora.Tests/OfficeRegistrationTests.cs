using Fliquora.Core.Converters;

namespace Fliquora.Tests;

public sealed class OfficeRegistrationTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\Microsoft Office\\Root\\Office16\\WINWORD.EXE\" /Automation", "WINWORD", true)]
    [InlineData("C:\\Program Files\\Microsoft Office\\Root\\Office16\\POWERPNT.EXE /AUTOMATION", "POWERPNT", true)]
    [InlineData(" C:\\PROGRA~1\\MICROS~1\\Office16\\excel.exe /automation", "EXCEL", true)]
    [InlineData("C:\\Users\\User\\Kingsoft\\office6\\wps.exe /Automation", "WINWORD", false)]
    [InlineData("\"C:\\Users\\User\\Kingsoft\\office6\\wpp.exe\" /Automation", "POWERPNT", false)]
    [InlineData("C:\\Users\\User\\Kingsoft\\office6\\et.exe /automation", "EXCEL", false)]
    [InlineData(null, "WINWORD", false)]
    [InlineData("", "EXCEL", false)]
    public void Only_The_Expected_Office_Server_Is_Advertised(string? command, string process, bool available)
        => Assert.Equal(available, OfficeConverter.IsMicrosoftServerCommand(command, process));
}
