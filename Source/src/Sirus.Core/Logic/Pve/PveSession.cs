using System.Collections.Immutable;

namespace Sirus.Core.Logic.Pve;

// One local run. Only the WPF layer knows about rotation libraries. The callback
// returns a display label for a fictional encounter, never an input command.
public readonly record struct Encounter(string Opponent, bool Attacked, int Enemies = 1, bool Boss = false);
public sealed partial class PveSession
{
    private readonly SessionJournal _journal = new();
    private readonly Func<Encounter, string?>? _preview;
    private readonly HashSet<(string Kind, string Id)> _received = [];
    private readonly DateTimeOffset _started = DateTimeOffset.Now;

    public Guid Id { get; } = Guid.NewGuid();
    public PveProfile Profile { get; }
    public SessionState State => _journal.State;
    public TimeSpan Active => _journal.Active;
    public IReadOnlyList<JournalEntry> Log => _journal.Entries;
    public string Current { get; private set; } = "Пример готов к запуску";
    public string? LastSkip { get; private set; }
    public PveReport? Report { get; private set; }
    public bool Running => State == SessionState.Running;
    public bool WaitingForPlayer { get; private set; }
    public int FreeSlots { get; private set; }

    public PveSession(PveProfile profile, Func<Encounter, string?>? preview = null, BagReview? review = null)
    {
        profile.Check();
        if (profile.NeedsRotation && (profile.Rotation == null || preview == null))
            throw new InvalidDataException("Выберите сохранённую ротацию этой специализации.");
        Profile = profile;
        _preview = preview;
        if (profile.Mode == PveMode.Disenchant && review != null)
            Id = review.Id;
        _salvage = new(profile.Salvage, profile.Character, Id);
        FreeSlots = Plan.FreeSlots;
        Note("Демо · локальные события · " + profile.Character + " / " + profile.Spec);
        switch (profile.Mode)
        {
            case PveMode.Hunt:
            case PveMode.Skin:
                StartHunt();
                break;
            case PveMode.Disenchant:
                StartBags(review);
                break;
        }
    }

    public string Goal => DescribeGoal(Profile);
    public static string DescribeGoal(PveProfile profile) => profile.Mode switch
    {
        PveMode.Skin => $"Кожа · {profile.Hunt.SkinGoal} ед.",
        PveMode.Disenchant => "Разобрать выбранное",
        _ => profile.Hunt.Goal switch
        {
            HuntGoal.Leather => $"Кожа · {profile.Hunt.Amount} ед.",
            HuntGoal.Loot => $"Обычная добыча · {profile.Hunt.Amount} шт.",
            HuntGoal.Minutes => $"Активное время · {profile.Hunt.Minutes} мин",
            _ => $"Целевые убийства · {profile.Hunt.Amount}"
        }
    };

    public string Progress => Profile.Mode switch
    {
        PveMode.Skin => $"{Leather}/{Plan.SkinGoal}",
        PveMode.Disenchant => $"{Disenchanted}/{_batchSize}",
        _ => Plan.Goal == HuntGoal.Minutes
            ? $"{(int)Active.TotalMinutes}/{Plan.Minutes} мин" : $"{HuntValue}/{Plan.Amount}"
    };

    public PveTotals Totals => new(Kills, Defenses, Loot, Skinned, Leather, Skipped, Deaths, FreeSlots,
        Idle, _bySpecies.ToImmutableDictionary(), Disenchanted, _salvage.Materials, NeedsBagCheck);

    public string Rate(int quantity) => Active == TimeSpan.Zero ? "—" :
        Math.Round(quantity / Active.TotalHours, 1).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

    // One step consumes at most one simulated interval. Paused and stopped
    // sessions consume no events, even if a timer tick had already been queued.
    public void Step()
    {
        if (!Running || WaitingForPlayer)
            return;
        TimeSpan delta = TimeSpan.FromSeconds(10);
        if (Profile.Mode is PveMode.Hunt or PveMode.Skin)
        {
            var remaining = TimeSpan.FromMinutes(Plan.Minutes) - Active;
            if (remaining <= delta)
            {
                _journal.Advance(_journal.Elapsed + remaining);
                Stop(Profile.Mode == PveMode.Hunt && Plan.Goal == HuntGoal.Minutes
                    ? "Цель по времени достигнута" : "Истёк лимит времени");
                return;
            }
        }
        _journal.Advance(_journal.Elapsed + delta);
        switch (Profile.Mode)
        {
            case PveMode.Hunt:
            case PveMode.Skin:
                AdvanceHunt();
                break;
            case PveMode.Disenchant:
                AdvanceBags();
                break;
        }
    }

    public void PlayToDecision()
    {
        for (int i = 0; i < 1500 && Running && !WaitingForPlayer; i++)
            Step();
    }

    public void Pause()
    {
        if (Running)
            _journal.Pause(_journal.Elapsed, "Пауза пользователя");
    }

    public void Resume()
    {
        if (State == SessionState.Paused)
            _journal.Resume(_journal.Elapsed);
    }

    public PveReport Stop(string reason = "Остановлено пользователем")
    {
        if (Report != null)
            return Report;
        WaitingForPlayer = false;
        _carcass = null;
        _opponent = null;
        _salvage.Cancel();
        Current = reason;
        return Report = new(Id, _started, Profile, _journal.Stop(_journal.Elapsed, reason), Goal, Progress, Totals);
    }

    private bool First(string kind, string id) => Running && _received.Add((kind, id));

    private void Note(string text, JournalKind kind = JournalKind.Notice)
    {
        if (!Running)
            return;
        _journal.Add(kind, text);
        Current = text;
        if (kind == JournalKind.Skip)
            LastSkip = text;
    }

    private bool Review(Encounter encounter)
    {
        var suggestion = _preview?.Invoke(encounter);
        if (string.IsNullOrWhiteSpace(suggestion))
        {
            Stop($"«{encounter.Opponent}» · нет подходящего правила. Проверьте ротацию в симуляторе.");
            return false;
        }
        Note($"{(encounter.Attacked ? "Самооборона" : "Бой")} · {encounter.Opponent} · {suggestion}", JournalKind.Attempt);
        return true;
    }
}
