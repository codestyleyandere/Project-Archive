using Sirus.Core.Host;
using Sirus.Core.Logic;
using Xunit;

namespace Sirus.Tests;

public sealed class SessionJournalTests
{
    [Fact]
    public void TwoPausesGiveOneReportWithActiveTimeAndStableTotals()
    {
        var time = new ManualClock();
        var run = new DemoRun(time);
        run.Pause(new SessionReport(3600, 3400, 10, 1, TimeSpan.FromMinutes(2)));
        time.Add(45);
        run.Resume();
        run.Pause(new SessionReport(1800, 1700, 2, 0, TimeSpan.FromMinutes(1)));
        time.Add(75);
        run.Resume();
        var last = new SessionReport(5400, 5100, 11, 2, TimeSpan.FromMinutes(3));
        var report = run.Stop(last, "По команде");
        Assert.Same(report, run.Stop(last, "Повторная команда"));
        Assert.Equal(TimeSpan.FromMinutes(6), report.Session.Active);
        Assert.Equal(TimeSpan.FromMinutes(2), report.Session.Paused);
        Assert.Equal(TimeSpan.FromMinutes(8), report.Session.Elapsed);
        Assert.Equal(new SessionReport(10800, 10200, 23, 3, TimeSpan.FromMinutes(6)), report.Totals);
        Assert.Equal(30, report.Totals.Frequency);
        Assert.Equal("По команде", report.Session.Reason);
        Assert.Equal(new[] { JournalKind.Start, JournalKind.Pause, JournalKind.Resume,
            JournalKind.Pause, JournalKind.Resume, JournalKind.Stop }, report.Session.Entries.Select(x => x.Kind));
        Assert.Equal(SessionState.Stopped, run.State);
    }

    [Fact]
    public void StopDuringPauseNeverAddsIdleTimeOrAnExtraSegment()
    {
        var time = new ManualClock();
        var run = new DemoRun(time);
        run.Pause(new SessionReport(55, 54, 53, 0, TimeSpan.FromSeconds(2)));
        time.Add(17);
        var report = run.Stop(null, "Стоп");
        Assert.Equal(TimeSpan.FromSeconds(2), report.Session.Active);
        Assert.Equal(TimeSpan.FromSeconds(17), report.Session.Paused);
        Assert.Equal(55, report.Totals.Snapshots);
        Assert.Single(report.Session.Entries, x => x.Kind == JournalKind.Stop);
    }

    [Fact]
    public void InvalidMovesDoNotChangeTimeHistoryOrTheFinalReport()
    {
        var journal = new SessionJournal();
        journal.Pause(TimeSpan.FromMinutes(1));
        Assert.Throws<InvalidOperationException>(() => journal.Pause(TimeSpan.FromMinutes(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => journal.Resume(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromMinutes(1), journal.Elapsed);
        journal.Resume(TimeSpan.FromMinutes(3));
        var report = journal.Stop(TimeSpan.FromMinutes(4), "Цель достигнута");
        Assert.Throws<InvalidOperationException>(() => journal.Advance(TimeSpan.FromMinutes(6)));
        Assert.Throws<InvalidOperationException>(() => journal.Add(JournalKind.Notice, "После остановки"));
        Assert.Same(report, journal.Stop(TimeSpan.FromMinutes(12), "Случайный повтор"));
        Assert.Equal(TimeSpan.FromMinutes(2), report.Active);
        Assert.Equal(TimeSpan.FromMinutes(2), report.Paused);
        Assert.Equal(4, report.Entries.Length);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _seconds;
        public override long TimestampFrequency => 1;
        public override long GetTimestamp() => _seconds;
        internal void Add(int seconds) => _seconds += seconds;
    }
}
