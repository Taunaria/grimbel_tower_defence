using Grimbel.Map;
using Xunit;
using static Grimbel.Map.MenuFlow.Page;

namespace Grimbel.Tests;

public class MenuFlowTests
{
    [Fact]
    public void MainOriginSurvivesChildrenAndEndsAtGameStart()
    {
        var flow=new MenuFlow();
        flow.Push(Main,"solo");
        flow.Push(Solo,"profiles");
        flow.Push(Profiles,"new");
        Assert.True(flow.FromMain);
        flow.Back();
        flow.Back();
        Assert.True(flow.FromMain);
        Assert.Equal("solo",flow.Focus);
        flow.Clear();
        Assert.False(flow.FromMain);
        flow.Push(Workshop,"settings");
        flow.Push(Solo,"save");
        Assert.False(flow.FromMain);
    }

    [Theory]
    [InlineData("size")]
    [InlineData("language")]
    public void ReturnToCallerWithIndependentSelection(string caller)
    {
        var flow=new MenuFlow();
        flow.Push(Workshop,caller);
        flow.Push(TextSize,"large","normal");
        flow.Register("large",()=>flow.Select("large"));
        flow.Register("preview",()=>flow.Push(Preview,"back"));
        flow.Activate("large");
        flow.Move(false);
        flow.Activate(flow.Focus);
        flow.Push(Dialog,"cancel");
        flow.Back();
        Assert.Equal("back",flow.Focus);
        flow.Back();
        Assert.Equal("large",flow.Selection);
        Assert.Equal("preview",flow.Focus);
        flow.Back();
        Assert.Equal(caller,flow.Focus);
        flow.Back();
        Assert.False(flow.Open);
    }

    [Fact]
    public void DialogOwnsFocusAndInvalidatesOldActions()
    {
        var flow=new MenuFlow();
        int calls=0;
        flow.Push(Workshop,"open");
        flow.Register("open",()=>flow.Push(Dialog,"cancel"));
        flow.Register("under",()=>calls++);
        flow.Activate("open");
        flow.Register("cancel",flow.Back);
        flow.Register("confirm",()=>calls++);
        flow.Activate("under");
        flow.Move(true);
        Assert.Equal("confirm",flow.Focus);
        flow.Move(false);
        flow.Activate(flow.Focus);
        flow.Activate("confirm");
        Assert.Equal(0,calls);
        Assert.Equal(Workshop,flow.Top);
        flow.BeginLayout();
        flow.Register("safe",()=>calls++);
        flow.EndLayout();
        Assert.Equal("safe",flow.Focus);
        flow.Activate(flow.Focus);
        Assert.Equal(1,calls);
    }
}
