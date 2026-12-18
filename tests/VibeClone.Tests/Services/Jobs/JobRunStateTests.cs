using VibeClone.Services.Jobs;

namespace VibeClone.Tests.Services.Jobs;

/// <summary>The log of the current run: appended line by line, its text made when read.</summary>
public sealed class JobRunStateTests
{
    [Fact]
    public void New_EmptyLog()
    {
        var run = new JobRunState();

        Assert.Equal("", run.Log);
        Assert.Equal(0, run.LogLength);
    }

    [Fact]
    public void AppendLog_LinesWithTheirLineBreak()
    {
        var run = new JobRunState();

        run.AppendLog("ligne 1");
        run.AppendLog("");
        run.AppendLog("ligne 3");

        Assert.Equal("ligne 1\n\nligne 3\n", run.Log);
        Assert.Equal(run.Log.Length, run.LogLength);
    }

    [Fact]
    public void AppendLog_AfterARead_TheNextReadHasTheNewLine()
    {
        var run = new JobRunState();
        run.AppendLog("a");
        Assert.Equal("a\n", run.Log);

        run.AppendLog("b");

        Assert.Equal("a\nb\n", run.Log);
    }

    [Fact]
    public void Log_ReadTwiceWithoutChange_SameText()
    {
        var run = new JobRunState();
        run.AppendLog("a");

        Assert.Same(run.Log, run.Log);
    }

    [Fact]
    public void Log_Set_ReplacesEverything_ThenAppendedTo()
    {
        var run = new JobRunState();
        run.AppendLog("ancien");

        run.Log = "début\n";
        Assert.Equal("début\n", run.Log);
        run.AppendLog("suite");

        Assert.Equal("début\nsuite\n", run.Log);
        Assert.Equal(12, run.LogLength);
    }

    [Fact]
    public void LogFrom_WhatWasAddedSinceThatLength()
    {
        var run = new JobRunState { Log = "a\n" };
        var before = run.LogLength;
        run.AppendLog("b");
        run.AppendLog("c");

        Assert.Equal("b\nc\n", run.LogFrom(before));
        Assert.Equal("", run.LogFrom(run.LogLength));
        Assert.Equal(run.Log, run.LogFrom(0));
    }
}
