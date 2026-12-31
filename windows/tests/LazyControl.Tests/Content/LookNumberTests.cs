using LazyControl.Core;

namespace LazyControl.Tests.Content;

public sealed class LookNumberTests
{
    public static TheoryData<string> LooksAtThePc => ContentSamples.Names("contentLooks", sample => sample.GetProperty("side").GetString() == "pc");

    [Fact]
    public void EachLookHasAHigherNumberAlsoAfterA0()
    {
        var look = new LookNumber();
        var sent = new List<int>();
        void Begin()
        {
            Assert.True(look.TryBegin());
            sent.Add(look.Value);
        }
        Begin();
        Begin();
        look.End();
        sent.Add(look.Value);
        Begin();
        Assert.Equal([1, 2, 0, 3], sent);
    }

    [Fact]
    public void AfterTheHighestNumberNoLookBegins()
    {
        var look = new LookNumber(2147483646);
        Assert.True(look.TryBegin());
        Assert.Equal(2147483647, look.Value);
        Assert.False(look.TryBegin());
        Assert.Equal(2147483647, look.Value);
        look.End();
        Assert.False(look.TryBegin());
        Assert.Equal(0, look.Value);
    }

    [Theory]
    [MemberData(nameof(LooksAtThePc))]
    public void ThePcTakesOnlyThePresentLook(string name)
    {
        var sample = ContentSamples.Find("contentLooks", name);
        var effect = LookNumber.EffectOf(sample.GetProperty("on").GetInt32(), sample.GetProperty("open").GetBoolean(), sample.GetProperty("look").GetInt32());
        Assert.Equal(sample.GetProperty("effect").GetString(), effect switch
        {
            LookEffect.Takes => "takes",
            LookEffect.Waits => "waits",
            _ => "refuses"
        });
    }
}
