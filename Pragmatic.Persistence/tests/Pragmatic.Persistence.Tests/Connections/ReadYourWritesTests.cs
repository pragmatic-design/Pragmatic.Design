using Pragmatic.Persistence.Connections;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.Connections;

/// <summary>
///     The window after a write (#1146), kept in the process: whose it is, how long it lasts, and the setting that turns it off.
/// </summary>
public sealed class ReadYourWritesTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (ReadYourWrites Window, Clock Clock) Make(TimeSpan window)
    {
        var clock = new Clock();
        return (new ReadYourWrites(new ReadYourWritesOptions { Window = window }, clock: clock), clock);
    }

    [Fact]
    public async Task AWriter_ReadsThePrimary_UntilTheWindowHasPassed()
    {
        var (window, clock) = Make(TimeSpan.FromSeconds(5));

        (await window.WroteRecentlyAsync("t1", "ada")).Should().BeFalse("the control: nothing written yet");

        await window.MarkWrittenAsync("t1", "ada");
        (await window.WroteRecentlyAsync("t1", "ada")).Should().BeTrue();

        clock.Now += TimeSpan.FromSeconds(5);
        (await window.WroteRecentlyAsync("t1", "ada")).Should().BeFalse("the window is over");
    }

    [Fact]
    public async Task TheWindow_IsTheWritersInTheirTenant()
    {
        var (window, _) = Make(TimeSpan.FromSeconds(5));

        await window.MarkWrittenAsync("t1", "ada");

        (await window.WroteRecentlyAsync("t1", "bob")).Should().BeFalse("another caller wrote nothing");
        (await window.WroteRecentlyAsync("t2", "ada")).Should().BeFalse("the same id in another tenant is another caller");
        (await window.WroteRecentlyAsync(null, "ada")).Should().BeFalse("no tenant is not tenant t1");
    }

    [Fact]
    public async Task IdsThatJoinTheSame_AreStillTwoCallers()
    {
        var (window, _) = Make(TimeSpan.FromSeconds(5));

        await window.MarkWrittenAsync("t1:a", "b");

        (await window.WroteRecentlyAsync("t1", "a:b")).Should().BeFalse();
    }

    [Fact]
    public async Task AZeroWindow_MarksNobody()
    {
        var (window, _) = Make(TimeSpan.Zero);

        await window.MarkWrittenAsync("t1", "ada");

        (await window.WroteRecentlyAsync("t1", "ada")).Should().BeFalse();
    }

    [Fact]
    public async Task ACallerWithNoId_IsNotMarked()
    {
        var (window, _) = Make(TimeSpan.FromSeconds(5));

        await window.MarkWrittenAsync("t1", null);

        (await window.WroteRecentlyAsync("t1", null)).Should().BeFalse();
        (await window.WroteRecentlyAsync("t1", "")).Should().BeFalse();
    }

    [Fact]
    public void ANegativeWindow_IsRefused()
    {
        var act = () => new ReadYourWritesOptions { Window = TimeSpan.FromSeconds(-1) };

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
