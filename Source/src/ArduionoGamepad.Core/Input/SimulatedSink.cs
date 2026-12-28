using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Input;

// Имитирует события для тестов без отправки команд устройству. Защищает состояние при одновременной отмене.

/// <summary>Варианты записей в памяти симулятора ввода.</summary>
public enum SampleKind { Press, Release, Motion, ReleaseAll }

/// <summary>Одно наблюдаемое в тесте событие с необязательными параметрами.</summary>
public readonly record struct InputSample(SampleKind Kind, HidKey Key = default,
    int HoldMs = 0, int Dx = 0, int Dy = 0);

/// <summary>Хранит учебные события в памяти без изменения состояния клавиатуры или указателя в Windows.</summary>
public sealed class SimulatedSink : IInputSink
{
    private readonly object _gate = new();
    private readonly Dictionary<HidKey, TaskCompletionSource> _held = new();
    private readonly Queue<InputSample> _history = new();
    private readonly TimeProvider _clock;
    private readonly int _capacity;

    /// <summary>Задаёт источник времени для тестов и верхнюю границу истории.</summary>
    public SimulatedSink(TimeProvider? clock = null, int capacity = 128)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _clock = clock ?? TimeProvider.System;
        _capacity = capacity;
    }

    /// <summary>Снимок последних записей на момент чтения.</summary>
    public IReadOnlyList<InputSample> History
    {
        get { lock (_gate) return _history.ToArray(); }
    }

    /// <summary>Число ещё открытых состояний. После остановки проверяется ноль.</summary>
    public int HeldCount
    {
        get { lock (_gate) return _held.Count; }
    }

    // При заполнении очереди удаляем старейшее событие, сохраняя свежие.
    private void Record(InputSample sample)
    {
        if (_history.Count == _capacity)
            _history.Dequeue();
        _history.Enqueue(sample);
    }

    /// <summary>Моделирует интервал удержания. Параллельное повторное удержание того же маркера отклоняется.</summary>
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
                // Следующее нажатие может начаться раньше, чем продолжится обработка предыдущего.
                if (_held.TryGetValue(key, out var current) && current == released)
                {
                    _held.Remove(key);
                    Record(new InputSample(SampleKind.Release, key));
                }
            }
        }
    }

    /// <summary>Записывает смещение только в историю стенда.</summary>
    public Task MoveMouseAsync(int dx, int dy, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
            Record(new InputSample(SampleKind.Motion, Dx: dx, Dy: dy));
        return Task.CompletedTask;
    }

    /// <summary>Завершает все ожидающие образцы и фиксирует общий сброс.</summary>
    public Task ReleaseAllAsync(CancellationToken ct)
    {
        // Освобождение ресурсов должно завершиться и при отмене со стороны вызывающего кода.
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
