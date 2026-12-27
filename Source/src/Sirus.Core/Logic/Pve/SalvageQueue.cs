using System.Collections.Immutable;

namespace Sirus.Core.Logic.Pve;

// Immutable instance receipts survive a bag refresh. A slot is a location,
// never an identity. A missing receipt is terminal for this queue.
internal sealed class SalvageQueue(SalvagePlan filters, string owner, Guid id)
{
    private readonly Queue<BagItem> _ready = [];
    private readonly Dictionary<int, BagItem> _items = [];
    private readonly HashSet<string> _seen = [];
    private readonly HashSet<string> _done = [];
    private readonly Dictionary<string, int> _materials = [];
    private bool _cancelled;

    public int Count => _done.Count;
    public int Remaining => _ready.Count + (Pending == null ? 0 : 1);
    public BagItem? Pending { get; private set; }
    public BagItem? Next => _ready.TryPeek(out var item) ? item : null;
    public string? Conflict { get; private set; }
    public ImmutableDictionary<string, int> Materials => _materials.ToImmutableDictionary();
    public bool Done(string instance) => _done.Contains(instance);
    public void Update(BagItem item) => _items[item.Slot] = item;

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

    public void Reject(string reason)
    {
        Conflict ??= reason + " · требуется сверка сумок";
        Cancel();
    }

    public void Cancel()
    {
        _cancelled = true;
        _ready.Clear();
        Pending = null;
    }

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
