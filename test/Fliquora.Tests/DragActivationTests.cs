using Fliquora.Core.Services;
namespace Fliquora.Tests;
public class DragActivationTests
{
    [Fact]
    public void Modifier_Without_A_Drag_Does_Not_Activate()
    {
        var state = new DragActivationState(); Assert.False(state.KeyDown("Shift"));
        state.KeyUp("Shift"); state.PointerDown(100, 100); state.PointerMove(103, 102);
        Assert.False(state.KeyDown("Shift"));
    }
    [Fact]
    public void Drag_Activates_Once_Per_Key_Transition_And_Survives_Key_Release()
    {
        var state = new DragActivationState(); state.PointerDown(100, 100); state.PointerMove(120, 100);
        Assert.True(state.KeyDown("Shift")); Assert.False(state.KeyDown("Shift"));
        state.KeyUp("Shift"); Assert.True(state.IsDragging); Assert.True(state.KeyDown("Alt"));
        state.PointerUp(); state.KeyUp("Alt"); Assert.False(state.KeyDown("Alt"));
    }
    [Fact]
    public void Escape_Cancels_Until_A_New_Pointer_Drag_Begins()
    {
        var state = new DragActivationState(); state.PointerDown(0, 0); state.PointerMove(20, 20);
        state.Cancel(); state.PointerMove(100, 100); Assert.False(state.KeyDown("Shift"));
        state.KeyUp("Shift"); state.PointerUp(); state.PointerDown(-3000, 0); state.PointerMove(-2980, 0);
        Assert.True(state.KeyDown("Shift"));
    }
}
