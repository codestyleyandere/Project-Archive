using System.Collections.Immutable;

namespace Sirus.Core.Logic.Pve;

public sealed partial class PveSession
{
    private readonly SalvageQueue _salvage;
    private int _batchSize;
    private bool _afterLastKill;
    public int Disenchanted => _salvage.Count;
    public bool NeedsBagCheck => _salvage.Conflict != null;
    public ImmutableDictionary<string, int> Materials => _salvage.Materials;
    public string? InProgressItem => _salvage.Pending?.Id;
    public int BagRemaining => _salvage.Remaining;
    public bool Processed(string instance) => _salvage.Done(instance);

    private void StartBags(BagReview? review)
    {
        if (review == null || Profile.Salvage.Mode == SalvageMode.Off)
            throw new InvalidDataException("Выберите режим и просмотрите партию.");
        foreach (var item in review.Confirm(Profile))
            _salvage.Offer(item);
        _batchSize = _salvage.Remaining;
        Note($"Подтверждено вещей · {_batchSize}. Проверяю каждый экземпляр перед началом.");
    }

    private void OfferDrop(string sourceId)
    {
        if (OnlySkin || Profile.Salvage.Mode != SalvageMode.Fresh)
            return;
        var sword = BagItem.Sword("Д-" + sourceId, Loot + 10, Profile.Character, Id);
        var drop = (Loot % 3) switch
        {
            2 => sword with { Name = "Кольцо стража", Type = Gear.Ring, Flags = Protection.Favorite },
            0 => sword with { Name = "Ночная накидка", Type = Gear.Cloak, Quality = Quality.Rare },
            _ => sword
        };
        QueueDrop(drop);
    }

    private void QueueDrop(BagItem item)
    {
        string? reason = _salvage.Offer(item);
        Note(reason == null ? $"{item.Name} · {item.Id} · в очереди до конца сбора" :
            $"{item.Name} · оставлено в сумке · {reason}", reason == null ? JournalKind.Notice : JournalKind.Skip);
    }

    private void AdvanceBags()
    {
        var example = Profile.Mode == PveMode.Disenchant ? Profile.Salvage.Example : BagExample.Swords;
        if (_salvage.Pending is { } pending)
        {
            ConfirmItem(pending, example != BagExample.Unconfirmed);
            if (example == BagExample.Duplicate)
                ConfirmItem(pending, true);
            if (Running && Profile.Mode == PveMode.Disenchant && _salvage.Remaining == 0)
                Stop("Подтверждённая партия завершена");
            return;
        }
        if (_salvage.Next is not { } expected)
            return;
        bool combat = example == BagExample.Combat && First("combat", "bag");
        if (combat)
        {
            Note("Бой · следующая вещь ждёт окончания боя");
            return;
        }
        if (example == BagExample.Full)
            FreeSlots = 0;
        if (!HasRoom())
            return;
        if (example == BagExample.Replaced)
            _salvage.Update(expected with { Id = "Подмена" });
        if (example == BagExample.Protection)
            _salvage.Update(expected with { Flags = Protection.Equipped });
        string character = example == BagExample.Character ? "Другой персонаж" : Profile.Character;
        _salvage.Begin(character, combat, FreeSlots == 0);
        if (_salvage.Conflict is { } error)
            Stop(error);
        else if (_salvage.Pending != null)
            Note($"Ожидаю результат · {expected.Name} · {expected.Id}", JournalKind.Attempt);
    }

    private void ConfirmItem(BagItem pending, bool confirmed)
    {
        if (!Running)
            return;
        string material = pending.Quality == Quality.Green ? "Звёздная пыль" : "Осколок";
        int amount = pending.Quality == Quality.Green ? 2 : 1;
        if (_salvage.Confirm(pending.Id, material, confirmed ? amount : null))
            Note($"{pending.Name} · {pending.Id} · {material} +{amount}", JournalKind.Success);
        if (_salvage.Conflict is { } error)
            Stop(error);
    }
}
