using Sirus.Core.Model;

namespace Sirus.Core.Input;

public enum SampleKind { Press, Release, Motion, ReleaseAll }

public readonly record struct InputSample(SampleKind Kind, HidKey Key = default,
    int HoldMs = 0, int Dx = 0, int Dy = 0);

public sealed class SimulatedSink : IInputSink
{
    private readonly object _gate = new();
    private readonly Dictionary<HidKey, TaskCompletionSource> _held = new();
    private readonly Queue<InputSample> _history = new();
    private readonly TimeProvider _clock;
    private readonly int _capacity;

    public SimulatedSink(TimeProvider? clock = null, int capacity = 128)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _clock = clock ?? TimeProvider.System;
        _capacity = capacity;
    }

    public IReadOnlyList<InputSample> History
    {
        get { lock (_gate) return _history.ToArray(); }
    }

    public int HeldCount
    {
        get { lock (_gate) return _held.Count; }
    }

    private void Record(InputSample sample)
    {
        if (_history.Count == _capacity)
            _history.Dequeue();
        _history.Enqueue(sample);
    }

    public async Task PressAsync(HidKey key, int holdMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        InputChecks.Press(key, holdMs);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (!_held.TryAdd(key, released))
                throw new InvalidOperationException("Повторное удержание одного маркера.");
            Record(new InputSample(SampleKind.Press, key, holdMs));
        }
        try
        {
            using var timer = _clock.CreateTimer(static state =>
                ((TaskCompletionSource)state!).TrySetResult(), released,
                TimeSpan.FromMilliseconds(holdMs), Timeout.InfiniteTimeSpan);
            await released.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                // A new press can start before the previous continuation runs.
                if (_held.TryGetValue(key, out var current) && current == released)
                {
                    _held.Remove(key);
                    Record(new InputSample(SampleKind.Release, key));
                }
            }
        }
    }

    public Task MoveMouseAsync(int dx, int dy, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
            Record(new InputSample(SampleKind.Motion, Dx: dx, Dy: dy));
        return Task.CompletedTask;
    }

    public Task ReleaseAllAsync(CancellationToken ct)
    {
        // Cleanup must succeed even when the caller is already shutting down.
        lock (_gate)
        {
            foreach (var pending in _held.Values)
                pending.TrySetResult();
            _held.Clear();
            Record(new InputSample(SampleKind.ReleaseAll));
        }
        return Task.CompletedTask;
    }
}
