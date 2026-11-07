using TracaoGui.Core;

namespace TracaoGui.Core.Tests;

public class PicoCommandsTests
{
    [Theory]
    [InlineData(JogDirection.Plus, 60, "jog + 60")]
    [InlineData(JogDirection.Minus, 20, "jog - 20")]
    [InlineData(JogDirection.Plus, 1, "jog + 1")]
    [InlineData(JogDirection.Minus, 300, "jog - 300")]
    public void Jog_BuildsLine(JogDirection direction, int speed, string expected)
    {
        Assert.Equal(expected, PicoCommands.Jog(direction, speed));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(301)]
    [InlineData(-5)]
    public void Jog_RejectsOutOfRangeSpeed(int speed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PicoCommands.Jog(JogDirection.Plus, speed));
    }

    [Fact]
    public void SetGap_BuildsLineAndChecksRange()
    {
        Assert.Equal("gap 100", PicoCommands.SetGap(100));
        Assert.Equal("gap 40", PicoCommands.SetGap(40));
        Assert.Equal("gap 250", PicoCommands.SetGap(250));
        Assert.Throws<ArgumentOutOfRangeException>(() => PicoCommands.SetGap(39));
        Assert.Throws<ArgumentOutOfRangeException>(() => PicoCommands.SetGap(251));
    }

    [Theory]
    [InlineData("jog + 20", true)]
    [InlineData("JOG - 5", true)]
    [InlineData("ref", true)]
    [InlineData("goto", true)]
    [InlineData("clamp", true)]
    [InlineData("test", true)]
    [InlineData("return", true)]
    [InlineData("open", true)]
    [InlineData("mov 10", true)]
    [InlineData("ena 1", true)]
    [InlineData("  ref  ", true)]
    [InlineData("jog 0", false)]
    [InlineData("stop", false)]
    [InlineData("st", false)]
    [InlineData("in", false)]
    [InlineData("gap 100", false)]
    [InlineData("ack", false)]
    [InlineData("abort", false)]
    [InlineData("", false)]
    public void IsMotionCommand(string line, bool expected)
    {
        Assert.Equal(expected, PicoCommands.IsMotionCommand(line));
    }
}
