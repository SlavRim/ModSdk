using SlavRim.ModTool.Commands;

namespace SlavRim.ModTool.Tests;

public class PlayerLogTailTests
{
    [Fact]
    public void Tail_SkipsThePreviousRunsLogAndFollowsTheNewOne()
    {
        using var mod = new TestMod("1.7");
        var log = mod.PathOf("Player.log");
        File.WriteAllText(log, "previous run\n");
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddHours(-1));

        var output = new StringWriter();
        var exited = false;
        var tail = new PlayerLogTail(log, DateTime.UtcNow, output);
        var thread = new Thread(() => tail.Run(() => Volatile.Read(ref exited)));
        thread.Start();

        Thread.Sleep(600);
        // Unity rotates the old log and starts a new one.
        File.Move(log, mod.PathOf("Player-prev.log"));
        File.WriteAllText(log, "first ");
        Thread.Sleep(600);
        File.AppendAllText(log, "line\nsecond line\n");
        Thread.Sleep(600);
        File.WriteAllText(log, "after truncation\npartial");
        Thread.Sleep(600);
        Volatile.Write(ref exited, true);

        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        var text = output.ToString().Replace("\r\n", "\n");
        Assert.DoesNotContain("previous run", text);
        Assert.Contains("first line\nsecond line\n", text);
        Assert.Contains("after truncation\npartial", text);
    }

    [Fact]
    public void Tail_GivesUpWhenNoNewLogAppears()
    {
        using var mod = new TestMod("1.7");
        var output = new StringWriter();

        new PlayerLogTail(mod.PathOf("Player.log"), DateTime.UtcNow, output) { StartTimeout = TimeSpan.FromMilliseconds(300) }
            .Run(() => false);

        Assert.Contains("no new log appeared", output.ToString());
    }
}
