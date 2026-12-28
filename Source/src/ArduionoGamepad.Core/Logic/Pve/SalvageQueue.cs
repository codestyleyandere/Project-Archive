using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pve;

// Храним идентификатор экземпляра предмета. После обновления сумки в той же ячейке
// может оказаться другая вещь. Если исходный экземпляр исчез, останавливаем очередь.
internal sealed class SalvageQueue(SalvagePlan filters, string owner, Guid id)
{
    private readonly Queue<BagItem> _ready = [];
    private readonly Dictionary<int, BagItem> _items = [];
    private readonly HashSet<string> _seen = [];
    private readonly HashSet<string> _done = [];
    private readonly Dictionary<string, int> _materials = [];
    private bool _cancelled;

    /// <summary>Количество разных подтверждённых экземпляров.</summary>
    public int Count => _done.Count;
    /// <summary>Ещё не завершённые вещи с учётом ожидающей ответа.</summary>
    public int Remaining => _ready.Count + (Pending == null ? 0 : 1);
    /// <summary>Экземпляр между сверкой и подтверждением.</summary>
    public BagItem? Pending { get; private set; }
    /// <summary>Показывает начало очереди без извлечения.</summary>
    public BagItem? Next => _ready.TryPeek(out var item) ? item : null;
    /// <summary>Первая причина, из-за которой требуется сверка сумок.</summary>
    public string? Conflict { get; private set; }
    /// <summary>Копия суммарной добычи для отображения и отчёта.</summary>
    public ImmutableDictionary<string, int> Materials => _materials.ToImmutableDictionary();
    /// <summary>Проверяет учёт по номеру экземпляра, независимо от его слота.</summary>
    public bool Done(string instance) => _done.Contains(instance);
    /// <summary>Задаёт текущее состояние одного слота тестовых сумок.</summary>
    public void Update(BagItem item) => _items[item.Slot] = item;

    /// <summary>Проверяет фильтры и повторное поступление. При отказе возвращает причину.</summary>
    public string? Offer(BagItem item)
    {
        if (_cancelled || !_seen.Add(item.Id))
            return "Уже проверено";
        Update(item);
        string? exclude = filters.Exclusion(item, owner, id);
        if (exclude == null)
            _ready.Enqueue(item);
        return exclude;
    }

    /// <summary>Повторно сверяет владельца, слот и свойства вещи перед ожиданием результата.</summary>
    public void Begin(string character, bool combat, bool full)
    {
        if (_cancelled || Pending != null || Next == null || combat || full)
            return;
        var expected = _ready.Dequeue();
        if (owner != character || !_items.TryGetValue(expected.Slot, out var actual) || actual != expected ||
            filters.Exclusion(actual, character, id) != null)
        {
            Reject("Состав сумки, владелец или защита изменились");
            return;
        }
        Pending = actual;
    }

    /// <summary>Зачисляет материал ровно один раз при совпадении экземпляра и подтверждённом количестве.</summary>
    public bool Confirm(string instance, string? material, int? amount)
    {
        if (_cancelled || _done.Contains(instance))
            return false;
        if (Pending == null || Pending.Id != instance || !_items.TryGetValue(Pending.Slot, out var current) ||
            current != Pending || string.IsNullOrWhiteSpace(material) || amount is not > 0)
        {
            Reject("Нет достоверного подтверждения результата");
            return false;
        }
        _done.Add(instance);
        _materials[material] = checked(_materials.GetValueOrDefault(material) + amount.Value);
        _items.Remove(Pending.Slot);
        Pending = null;
        return true;
    }

    /// <summary>Фиксирует первый конфликт и прекращает обработку оставшейся очереди.</summary>
    public void Reject(string reason)
    {
        Conflict ??= reason + " · требуется сверка сумок";
        Cancel();
    }

    /// <summary>Сбрасывает незавершённые действия, оставляя подтверждённые результаты для отчёта.</summary>
    public void Cancel()
    {
        _cancelled = true;
        _ready.Clear();
        Pending = null;
    }

    /// <summary>Заново проверяет состав новой добычи после перерыва. Для ручной партии нужен новый просмотр.</summary>
    public void Refresh(IEnumerable<BagItem> current)
    {
        if (_cancelled)
            return;
        if (filters.Mode != SalvageMode.Fresh)
        {
            Reject("Для новой партии нужен новый предпросмотр");
            return;
        }
        if (Pending != null)
        {
            Reject("Не завершена сверка начатой вещи");
            return;
        }
        _ready.Clear();
        _items.Clear();
        _seen.Clear();
        foreach (var item in current)
            if (!_done.Contains(item.Id))
                Offer(item);
    }
}
