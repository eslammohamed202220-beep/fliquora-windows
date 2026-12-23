using System.IO;
using Fliquora.Core.Models;
using Fliquora.Core.Services;

namespace Fliquora.Tests;
public class ShortcutTests
{
    [Theory]
    [InlineData("shift + control + k", "Ctrl+Shift+K")]
    [InlineData("alt+ctrl", "Ctrl+Alt")]
    [InlineData("f8", "F8")]
    [InlineData("disabled", "Disabled")]
    [InlineData("ctrl+1", "Ctrl+1")]
    public void Shortcuts_Are_Normalized(string input,string expected) => Assert.Equal(expected,DragShortcuts.Normalize(input));
    [Theory]
    [InlineData("K")][InlineData("Win+F6")][InlineData("Alt+F4")][InlineData("Ctrl+W")]
    [InlineData("Ctrl+Ctrl")][InlineData("Ctrl+K+M")][InlineData("")][InlineData("Shift+")][InlineData("F13")]
    public void Invalid_And_Reserved_Shortcuts_Are_Rejected(string input) => Assert.Null(DragShortcuts.Normalize(input));
    [Fact]
    public void Disabled_Wheels_Can_Share_A_Value_But_Enabled_Wheels_Cannot()
    {
        Assert.Null(DragShortcuts.Validate(new[]{"F6","Disabled","Disabled"}));
        Assert.NotNull(DragShortcuts.Validate(new[]{"ctrl+shift","Shift+Ctrl","F8"}));
    }
    [Fact]
    public void Function_Keys_Only_Activate_After_Dragging_And_Ignore_Key_Repeat()
    {
        var settings=new AppSettings();var session=new DragShortcutSession();
        Assert.Null(session.KeyDown(0x75,settings));session.KeyUp(0x75,settings);
        session.PointerDown(0,0);session.PointerMove(30,0);
        Assert.Equal(WheelType.Conversions,session.KeyDown(0x75,settings));
        Assert.Null(session.KeyDown(0x75,settings));Assert.Null(session.KeyUp(0x75,settings));
        Assert.Equal(WheelType.Tools,session.KeyDown(0x76,settings));
        session.PointerUp();session.KeyUp(0x76,settings);Assert.Null(session.KeyDown(0x77,settings));
    }
    [Fact]
    public void Partial_Modifier_Chords_Do_Not_Activate_A_Subset_Wheel()
    {
        var settings=new AppSettings{ModifierKeyConversion="Shift",ModifierKeyTools="Ctrl+Shift",ModifierKeyActions="Ctrl+Alt"};
        var session=Dragging();Assert.Null(session.KeyDown(0xA0,settings));Assert.Null(session.KeyDown(0xA2,settings));
        Assert.Equal(WheelType.Tools,session.KeyUp(0xA2,settings));Assert.Null(session.KeyUp(0xA0,settings));
    }
    [Fact]
    public void Function_Chord_Does_Not_Fire_On_Release_As_A_Modifier_Only_Action()
    {
        var settings=new AppSettings{ModifierKeyConversion="Ctrl+K",ModifierKeyTools="Ctrl",ModifierKeyActions="Disabled"};
        var session=Dragging();Assert.Null(session.KeyDown(0xA2,settings));
        Assert.Equal(WheelType.Conversions,session.KeyDown(0x4B,settings));
        Assert.Null(session.KeyUp(0x4B,settings));Assert.Null(session.KeyUp(0xA2,settings));
    }
    [Fact]
    public void Extra_Keys_And_Disabled_Shortcuts_Never_Fall_Back_To_Actions()
    {
        var settings=new AppSettings{ModifierKeyConversion="Ctrl",ModifierKeyTools="Disabled",ModifierKeyActions="Disabled"};
        var session=Dragging();session.KeyDown(0xA2,settings);Assert.Null(session.KeyDown(0x75,settings));
        Assert.Null(session.KeyUp(0x75,settings));Assert.Null(session.KeyUp(0xA2,settings));
        Assert.Null(DragShortcuts.Match(settings,"Shift"));Assert.Null(DragShortcuts.Match(settings,"Disabled"));
    }
    [Fact]
    public void Keys_Held_Before_A_Drag_Do_Not_Activate_Upon_Release()
    {
        var settings=new AppSettings{ModifierKeyConversion="Shift"};var session=new DragShortcutSession();
        session.KeyDown(0xA0,settings);session.PointerDown(0,0);session.PointerMove(30,0);
        Assert.Null(session.KeyUp(0xA0,settings));session.KeyDown(0xA0,settings);
        Assert.Equal(WheelType.Conversions,session.KeyUp(0xA0,settings));
    }
    [Fact]
    public void Escape_Cancels_And_Reset_Removes_Stale_Held_Keys()
    {
        var settings=new AppSettings();var session=Dragging();session.Cancel();Assert.Null(session.KeyDown(0x75,settings));
        session.Reset();session.PointerDown(0,0);session.PointerMove(30,0);
        Assert.Equal(WheelType.Conversions,session.KeyDown(0x75,settings));
    }
    [Fact]
    public void Existing_Classic_Settings_Are_Preserved_While_New_Users_Get_Function_Keys()
    {
        string directory=Path.Combine(Path.GetTempPath(),"FliquoraShortcuts_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory,"settings.json"),"""{"ModifierKeyConversion":"Shift","ModifierKeyTools":"Alt","ModifierKeyActions":"Ctrl"}""");
            var loaded=new SettingsService(directory);Assert.Equal("Shift",loaded.Settings.ModifierKeyConversion);Assert.Equal("Alt",loaded.Settings.ModifierKeyTools);Assert.Equal("Ctrl",loaded.Settings.ModifierKeyActions);
            Assert.Equal("F6",new AppSettings().ModifierKeyConversion);Assert.Equal("F7",new AppSettings().ModifierKeyTools);Assert.Equal("F8",new AppSettings().ModifierKeyActions);
        }
        finally{Directory.Delete(directory,true);}
    }
    private static DragShortcutSession Dragging(){var session=new DragShortcutSession();session.PointerDown(0,0);session.PointerMove(30,0);return session;}
}
