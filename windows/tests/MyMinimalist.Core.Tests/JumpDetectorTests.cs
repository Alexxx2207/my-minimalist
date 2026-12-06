using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class JumpDetectorTests
{
    private static readonly DateTime Start = new(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ClockAndTicksAdvancingTogetherIsNotAJump()
    {
        var d = new JumpDetector();
        Assert.False(d.Observe(Start, 1_000));
        Assert.False(d.Observe(Start.AddSeconds(15), 16_000));
        Assert.False(d.Observe(Start.AddSeconds(31), 31_000)); // a one-second sync correction
    }

    [Fact]
    public void SettingTheClockForwardOrBackIsAJump()
    {
        var d = new JumpDetector();
        d.Observe(Start, 1_000);
        Assert.True(d.Observe(Start.AddHours(8), 16_000));
        Assert.False(d.Observe(Start.AddHours(8).AddSeconds(15), 31_000));
        Assert.True(d.Observe(Start, 46_000));
    }

    [Fact]
    public void ResetForgetsTheBaseline()
    {
        var d = new JumpDetector();
        d.Observe(Start, 1_000);
        d.Reset();
        Assert.False(d.Observe(Start.AddHours(3), 2_000));
    }
}
