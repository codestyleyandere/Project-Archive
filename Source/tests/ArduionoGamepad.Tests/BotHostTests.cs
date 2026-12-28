using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Input;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Readers;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки времени, отмены и обработки сбоев на изолированных подменах.</summary>
public sealed class BotHostTests
{
    private static readonly Intent Valid = new(new HidKey(1000), IntentKind.KeyDown, 10, "Тест");
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    // Даёт стенду образец с текущей отметкой времени.
    private static IWorldReader Demo() => new SimulatedWorldReader(Samples.Snapshot(), TimeProvider.System);

    // Собирает один экземпляр стенда из подмен конкретного теста.
    private static BotHost Host(IWorldReader reader, IInputSink output, IIntentPlanner? planner = null) =>
        new(reader, planner ?? new IntentPlanner([Valid]), new IntentValidator(), output);

    /// <summary>Пропуск тактов сохраняет исходное расписание без накопления задержек.</summary>
    [Fact]
    public void DeadlinesStayOnTheOriginalTimelineAndSkipMissedFrames()
    {
        var now = TimeSpan.Zero;
        for (int i = 0; i < 30 * 60; i++)
            now = LoopClock.NextDeadline(now);
        Assert.Equal(TimeSpan.FromMinutes(1), now);
        Assert.Equal(TimeSpan.FromTicks(10333334), LoopClock.NextDeadline(TimeSpan.FromMilliseconds(1015)));
    }

    /// <summary>После срабатывания защита ждёт повторного включения.</summary>
    [Fact]
    public void WatchdogFiresOnlyOnceUntilRearmed()
    {
        var watchdog = new Watchdog();
        Assert.False(watchdog.Check(TimeSpan.FromMilliseconds(499)));
        Assert.True(watchdog.Check(TimeSpan.FromMilliseconds(500)));
        Assert.False(watchdog.Check(TimeSpan.FromSeconds(2)));
        watchdog.Beat(TimeSpan.FromSeconds(3));
        Assert.False(watchdog.Check(TimeSpan.FromMilliseconds(3499)));
        Assert.True(watchdog.Check(TimeSpan.FromMilliseconds(3500)));
    }

    /// <summary>Пропажа снимков и завершение требуют сброса состояния.</summary>
    [Fact]
    public async Task MissingSnapshotsTriggerReleaseAndShutdownAlwaysResets()
    {
        var output = new ObservedSink();
        var host = Host(new SilentReader(), output);
        using var cancel = new CancellationTokenSource(Limit);
        var run = host.RunAsync(cancel.Token);
        await output.Released.Task.WaitAsync(Limit);
        cancel.Cancel();
        var report = await run.WaitAsync(Limit);
        Assert.Equal(0, report.Events);
        Assert.Equal(1, report.Timeouts);
        Assert.Equal(2, output.ReleaseCount);
    }

    /// <summary>Параллельный старт отклоняется, повторный после остановки разрешён.</summary>
    [Fact]
    public async Task ConcurrentStartFailsAndRepeatStartSucceeds()
    {
        var output = new ObservedSink();
        var host = Host(Demo(), output);
        using var cancel = new CancellationTokenSource(Limit);
        var run = host.RunAsync(cancel.Token);
        await output.Pressed.Task.WaitAsync(Limit);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.RunAsync(default));
        cancel.Cancel();
        var result = await run.WaitAsync(Limit);
        Assert.True(result.Events > 0);
        Assert.True(result.Snapshots >= result.Plans && result.Plans >= result.Events);
        Assert.Equal(1, output.ReleaseCount);
        var repeat = await host.RunAsync(new CancellationToken(true)).WaitAsync(Limit);
        Assert.Equal(0, repeat.Events);
        Assert.Equal(2, output.ReleaseCount);
    }

    /// <summary>Ошибка каталога сохраняет имя и завершает остальные задачи.</summary>
    [Fact]
    public async Task MissingOffsetStopsOtherWorkersAndPreservesNamedError()
    {
        var output = new ObservedSink();
        var error = await Assert.ThrowsAsync<OffsetMissingException>(() =>
            Host(new FailedReader(), output).RunAsync(default).WaitAsync(Limit));
        Assert.Equal("Sample", error.EntryName);
        Assert.Equal(1, output.ReleaseCount);
    }

    /// <summary>Сбой вычисления или записи не оставляет незавершённых удержаний.</summary>
    [Fact]
    public async Task FailedSolverAndExecutorCannotLeaveHolds()
    {
        var output = new ObservedSink();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Host(Demo(), output, new FailedPlanner()).RunAsync(default).WaitAsync(Limit));
        Assert.Equal(1, output.ReleaseCount);
        output.FailWrite = true;
        await Assert.ThrowsAsync<IOException>(() => Host(Demo(), output).RunAsync(default).WaitAsync(Limit));
        Assert.Equal(2, output.ReleaseCount);
    }

    /// <summary>Ожидание в одном обработчике не блокирует остальные проверки.</summary>
    [Fact]
    public async Task StalledExecutorCannotBlockReaderOrWatchdog()
    {
        var output = new ObservedSink { BlockWrite = true };
        using var timeout = new CancellationTokenSource(Limit);
        var run = Host(Demo(), output).RunAsync(timeout.Token);
        await output.Pressed.Task.WaitAsync(Limit);
        await output.Released.Task.WaitAsync(Limit);
        timeout.Cancel();
        var result = await run.WaitAsync(Limit);
        Assert.True(result.Snapshots > 1);
        Assert.True(result.Plans > 1);
        Assert.Equal(1, result.Timeouts);
        Assert.Equal(2, output.ReleaseCount);
    }

    /// <summary>Имитирует источник без новых данных.</summary>
    private sealed class SilentReader : IWorldReader
    {
        /// <summary>Отвечает отказом при каждом запросе образца.</summary>
        public bool TryRead(out WorldSnapshot snapshot)
        {
            snapshot = null!;
            return false;
        }
    }

    /// <summary>Источник для проверки именованной ошибки.</summary>
    private sealed class FailedReader : IWorldReader
    {
        /// <summary>Сообщает о недоступном тестовом параметре.</summary>
        public bool TryRead(out WorldSnapshot snapshot) => throw new OffsetMissingException("Sample", "Тест");
    }

    /// <summary>Имитирует ошибку на этапе расчёта.</summary>
    private sealed class FailedPlanner : IIntentPlanner
    {
        /// <summary>Всегда завершает расчёт исключением.</summary>
        public IReadOnlyList<Intent> Plan(WorldSnapshot snapshot, in GcdBudget budget) =>
            throw new InvalidDataException("Тест");
    }

    /// <summary>Тестовая подмена с сигналами для синхронизации независимых задач.</summary>
    private sealed class ObservedSink : IInputSink
    {
        internal readonly TaskCompletionSource Pressed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int ReleaseCount;
        // Удерживает тестовую операцию до отмены.
        internal bool BlockWrite { get; init; }
        // Имитирует сбой записи вместо успешного завершения.
        internal bool FailWrite { get; set; }

        /// <summary>Сигнализирует о начале операции или воспроизводит заданный сбой.</summary>
        public Task PressAsync(HidKey key, int holdMs, CancellationToken ct)
        {
            if (FailWrite) throw new IOException("Тест");
            Pressed.TrySetResult();
            return BlockWrite ? Task.Delay(Timeout.Infinite, ct) : Task.CompletedTask;
        }

        /// <summary>Помогает заметить неожиданный вызов вне сценария теста.</summary>
        public Task MoveMouseAsync(int dx, int dy, CancellationToken ct) => throw new NotSupportedException();

        /// <summary>Считает сбросы и уведомляет ожидающую задачу.</summary>
        public Task ReleaseAllAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref ReleaseCount);
            Released.TrySetResult();
            return Task.CompletedTask;
        }
    }
}
