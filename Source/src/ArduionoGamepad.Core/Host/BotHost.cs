using System.Collections.Immutable;
using System.Threading.Channels;
using ArduionoGamepad.Core.Input;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Readers;

namespace ArduionoGamepad.Core.Host;

// Связывает этапы технического стенда. Счётчики характеризуют измерения стенда и не являются результатом профессии.

/// <summary>Счётчики одного непрерывного отрезка консольного стенда.</summary>
public sealed record SessionReport(long Snapshots, long Plans, long Events, long Timeouts, TimeSpan Elapsed)
{
    /// <summary>Среднее число принятых снимков за секунду. Для пустого отрезка равно нулю.</summary>
    public double Frequency => Elapsed.TotalSeconds > 0 ? Snapshots / Elapsed.TotalSeconds : 0;
}

/// <summary>Координирует учебный источник, планирование и проверку решений с общей отменой.</summary>
public sealed class BotHost(IWorldReader reader, IIntentPlanner planner, IIntentValidator validator,
    IInputSink sink, TimeProvider? time = null)
{
    private readonly TimeProvider _clock = time ?? TimeProvider.System;
    private int _running;
    /// <summary>Связывает список предложений с исходным состоянием для повторной проверки.</summary>
    private sealed record Decision(WorldSnapshot Snapshot, ImmutableArray<Intent> Items);

    // Храним только последнее значение. Медленный потребитель не накапливает очередь просроченных снимков.
    private static Channel<T> Latest<T>() => Channel.CreateBounded<T>(new BoundedChannelOptions(1)
    {
        SingleReader = true,
        SingleWriter = true,
        FullMode = BoundedChannelFullMode.DropOldest,
        AllowSynchronousContinuations = false
    });

    /// <summary>Запускает один цикл, дожидается завершения его частей при отмене и возвращает счётчики.</summary>
    public async Task<SessionReport> RunAsync(CancellationToken ct)
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            throw new InvalidOperationException("Сеанс уже выполняется.");
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = shutdown.Token;
        long start = _clock.GetTimestamp();
        var frames = Latest<WorldSnapshot>();
        var decisions = Latest<Decision>();
        var beats = Latest<TimeSpan>();
        // Каждый счётчик меняет один поток. Итоги читаем после завершения всех потоков.
        long snapshots = 0, plans = 0, events = 0, timeouts = 0;

        async Task ReadLoop()
        {
            var cadence = new LoopClock(_clock);
            while (!token.IsCancellationRequested)
            {
                if (reader.TryRead(out var sample))
                {
                    frames.Writer.TryWrite(sample);
                    snapshots++;
                }
                await cadence.WaitAsync(token).ConfigureAwait(false);
            }
        }

        GcdBudget Budget(WorldSnapshot sample) =>
            new(sample, _clock.GetUtcNow().ToUnixTimeMilliseconds());

        async Task SolveLoop()
        {
            await foreach (var sample in frames.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var items = planner.Plan(sample, Budget(sample)).ToImmutableArray();
                decisions.Writer.TryWrite(new Decision(sample, items));
                plans++;
            }
        }

        async Task ExecuteLoop()
        {
            await foreach (var decision in decisions.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                var sample = decision.Snapshot;
                var budget = Budget(sample);
                if (!budget.IsFresh)
                    continue;
                beats.Writer.TryWrite(_clock.GetElapsedTime(start));
                foreach (var intent in decision.Items)
                {
                    if (!validator.Validate(intent, sample, budget, out _))
                        continue;
                    switch (intent.Kind)
                    {
                        case IntentKind.KeyDown:
                            await sink.PressAsync(intent.Key, 1, token).ConfigureAwait(false);
                            break;
                        case IntentKind.KeyUp:
                            await sink.ReleaseAllAsync(token).ConfigureAwait(false);
                            break;
                        default:
                            throw new NotSupportedException("Нет координат для движения.");
                    }
                    events++;
                    break;
                }
            }
        }

        async Task MonitorLoop()
        {
            var watchdog = new Watchdog();
            while (!token.IsCancellationRequested)
            {
                while (beats.Reader.TryRead(out var heartbeat))
                    watchdog.Beat(heartbeat);
                var now = _clock.GetElapsedTime(start);
                if (watchdog.Check(now))
                {
                    await sink.ReleaseAllAsync(CancellationToken.None).ConfigureAwait(false);
                    timeouts++;
                }
                if (watchdog.Fired)
                    await beats.Reader.WaitToReadAsync(token).ConfigureAwait(false);
                else
                {
                    var wait = watchdog.Remaining(now);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(wait.TotalMilliseconds)),
                        _clock, token).ConfigureAwait(false);
                }
            }
        }

        Task Worker(Func<Task> run) => Task.Run(async () =>
        {
            try { await run().ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch
            {
                await shutdown.CancelAsync().ConfigureAwait(false);
                throw;
            }
        });

        try
        {
            await Task.WhenAll(Worker(ReadLoop), Worker(SolveLoop), Worker(ExecuteLoop),
                Worker(MonitorLoop)).ConfigureAwait(false);
            return new SessionReport(snapshots, plans, events, timeouts, _clock.GetElapsedTime(start));
        }
        finally
        {
            try { await sink.ReleaseAllAsync(CancellationToken.None).ConfigureAwait(false); }
            finally { Volatile.Write(ref _running, 0); }
        }
    }
}
