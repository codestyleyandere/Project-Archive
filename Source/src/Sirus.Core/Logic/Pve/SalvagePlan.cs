using System.Collections.Immutable;

namespace Sirus.Core.Logic.Pve;

public enum SalvageMode { Off, Batch, Fresh }
public enum BagExample { Swords, Replaced, Unconfirmed, Character, Combat, Full, Protection, Duplicate }
public enum Quality { Green, Rare, Epic }
public enum Gear { Any, Weapon, Ring, Cloak }
public enum Origin { Any, Drop, Craft, Reward }
[Flags]
public enum Protection { None = 0, Equipped = 1, Set = 2, Favorite = 4, Locked = 8, Quest = 16 }

public sealed record SalvagePlan
{
    public SalvageMode Mode { get; init; }
    public BagExample Example { get; init; }
    public Quality Quality { get; init; } = Quality.Green;
    public Gear Gear { get; init; }
    public Origin Source { get; init; }
    public int MinLevel { get; init; } = 1;
    public int MaxLevel { get; init; } = 999;
    public string Allow { get; init; } = "Лесной меч";
    public string Never { get; init; } = "";
    public bool AllowRewards { get; init; }

    internal void Check()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Example) || !Enum.IsDefined(Quality) ||
            !Enum.IsDefined(Gear) || !Enum.IsDefined(Source))
            throw new InvalidDataException("Проверьте параметры распыления.");
        PveProfile.Range(MinLevel, 1, 999, "Минимальный уровень");
        PveProfile.Range(MaxLevel, MinLevel, 999, "Максимальный уровень");
        PveProfile.List(Allow, "Разрешить");
        PveProfile.List(Never, "Никогда не распылять");
    }

    public string? Exclusion(BagItem item, string character, Guid session)
    {
        if (Mode == SalvageMode.Off)
            return "Распыление выключено";
        if (string.IsNullOrWhiteSpace(item.Id) || item.Owner != character || item.ReceivedIn == null ||
            item.Source is null or Origin.Any || !Enum.IsDefined(item.Source.Value))
            return "Нет подтверждения владельца или происхождения";
        if (HuntPlan.Names(Never).Contains(item.Name, StringComparer.OrdinalIgnoreCase))
            return "В списке запретов";
        if (item.Flags != Protection.None)
            return item.Flags switch
            {
                null => "Статус защиты неизвестен", Protection.Equipped => "Надето на персонажа",
                Protection.Set => "Сохранённый комплект", Protection.Favorite => "Избранное",
                Protection.Locked => "Заблокировано", Protection.Quest => "Квестовый предмет",
                _ => "Защищённая вещь"
            };
        if (item.CanDisenchant != true)
            return "Возможность распыления не подтверждена";
        if (item.Source == Origin.Reward && !AllowRewards)
            return "Награда за задание";
        if (Mode == SalvageMode.Fresh && (session == Guid.Empty || item.ReceivedIn != session))
            return "Уже был в сумке до запуска";
        if (item.Quality != Quality)
            return "Другое качество";
        if (item.Level < MinLevel || item.Level > MaxLevel)
            return "Уровень вне фильтра";
        if (item.Type == Gear.Any || !Enum.IsDefined(item.Type) || Gear != Gear.Any && item.Type != Gear)
            return "Тип экипировки не подходит";
        if (Source != Origin.Any && item.Source != Source)
            return "Другой источник";
        if (!HuntPlan.Names(Allow).Contains(item.Name, StringComparer.OrdinalIgnoreCase))
            return "Нет явного разрешения";
        return null;
    }
}

public sealed record BagItem(string Id, string Name, int Slot, string? Owner, Guid? ReceivedIn,
    Quality Quality = Quality.Green, int Level = 36, Gear Type = Gear.Weapon,
    Origin? Source = Origin.Drop, Protection? Flags = Protection.None, bool? CanDisenchant = true)
{
    internal static BagItem Sword(string id, int slot, string owner, Guid session) =>
        new(id, "Лесной меч", slot, owner, session);
}

public sealed record BagRow(BagItem Item, string? Exclusion);

public sealed class BagReview
{
    private readonly HashSet<string> _selected;
    private readonly PveProfile _profile;
    public Guid Id { get; } = Guid.NewGuid();
    public ImmutableArray<BagRow> Rows { get; }
    public int Count => _selected.Count;
    public bool Confirmed { get; private set; }

    public BagReview(PveProfile profile)
    {
        profile.Check();
        _profile = profile;
        var sword = BagItem.Sword("М-02", 2, profile.Character, Id);
        BagItem[] items =
        [
            sword with { Id = "М-01", Slot = 1, ReceivedIn = Guid.Empty },
            sword,
            sword with { Id = "К-03", Name = "Кольцо стража", Slot = 3, Type = Gear.Ring, Flags = Protection.Favorite },
            sword with { Id = "Н-04", Name = "Ночная накидка", Slot = 4, Type = Gear.Cloak, Quality = Quality.Rare },
            sword with { Id = "М-05", Slot = 5, Flags = null },
            sword with { Id = "М-06", Slot = 6, Source = Origin.Reward }
        ];
        Rows = [.. items.Select(item => new BagRow(item, profile.Salvage.Exclusion(item, profile.Character, Id)))];
        _selected = Rows.Where(r => r.Exclusion == null).Select(r => r.Item.Id).ToHashSet();
    }

    public bool Selected(string id) => _selected.Contains(id);
    public void Select(string id, bool include)
    {
        if (Confirmed || !Rows.Any(r => r.Item.Id == id && r.Exclusion == null))
            return;
        if (include) _selected.Add(id);
        else _selected.Remove(id);
    }

    internal BagItem[] Confirm(PveProfile profile)
    {
        if (Confirmed || _profile != profile || Count == 0 || profile.Salvage.Mode == SalvageMode.Off)
            throw new InvalidDataException("Сверьте состав партии и фильтры перед подтверждением.");
        Confirmed = true;
        return Rows.Where(r => Selected(r.Item.Id)).Select(r => r.Item).ToArray();
    }
}
