namespace Sirus.Core.Logic.Pve;

internal sealed record Creature(string Id, string Species, string Zone, int Distance = 8,
    bool Busy = false, bool Available = true, bool Elite = false, int Group = 1,
    bool Attacker = false, bool Own = true, bool Skill = true, bool Tool = true,
    int Leather = 2, bool Reachable = true);

public sealed partial class PveSession
{
    private HuntPlan Plan => Profile.Hunt;
    private bool OnlySkin => Profile.Mode == PveMode.Skin;
    private readonly Dictionary<string, int> _bySpecies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _attempts = [];
    private readonly Dictionary<string, TimeSpan> _deferUntil = [];
    private Creature? _opponent, _carcass;
    private bool _looted;
    private int _huntFrame, _routeIndex, _skinAttempts;
    private TimeSpan _idleStreak;
    public int Kills { get; private set; }
    public int Defenses { get; private set; }
    public int Skinned { get; private set; }
    public int Skipped { get; private set; }
    public int Loot { get; private set; }
    public int Leather { get; private set; }
    public int Deaths { get; private set; }
    public TimeSpan Idle { get; private set; }
    private int HuntValue => Plan.Goal switch
    {
        HuntGoal.Leather => Leather, HuntGoal.Loot => Loot, _ => Kills
    };

    private void StartHunt()
    {
        if (!OnlySkin && ((Plan.Goal == HuntGoal.Leather && !Plan.Skin) ||
            (Plan.Goal is HuntGoal.Loot or HuntGoal.Leather && !Plan.Loot)))
            throw new InvalidDataException("Для цели по добыче включите сбор, а для кожи также снятие шкур.");
        if (HasRoom())
            Note($"{Plan.Zone} · {(OnlySkin ? "Сбор после боя игрока" : "Поиск целей")} · {Goal}");
    }

    private bool HasRoom()
    {
        if (FreeSlots > Plan.Reserve)
            return true;
        Stop(FreeSlots == 0 ? "Сумки заполнены" : "Достигнут резерв мест в сумках");
        return false;
    }

    // Settings are evaluated against observations, not against the desired result.
    internal Creature? Choose(IEnumerable<Creature> seen)
    {
        var priority = HuntPlan.Names(Plan.Species);
        var excluded = HuntPlan.Names(Plan.Exclude);
        var choices = new List<(Creature Mob, int Rank)>();
        foreach (var mob in seen)
        {
            int rank = Array.FindIndex(priority, s => s.Equals(mob.Species, StringComparison.OrdinalIgnoreCase));
            string? reason = mob.Zone != Plan.Zone || mob.Distance > Plan.Radius ? "вне границ зоны" :
                rank < 0 ? "вид не выбран" :
                excluded.Contains(mob.Species, StringComparer.OrdinalIgnoreCase) ? "исключение профиля" :
                mob.Busy ? "цель занята" : !mob.Available ? "цель недоступна" :
                mob.Elite && Plan.SkipElite ? "элитная цель" : mob.Group > Plan.GroupLimit ? "слишком большая группа" :
                _deferUntil.GetValueOrDefault(mob.Id) > Active ? "временный пропуск после неудач" : null;
            if (reason != null)
                Skip(mob, reason);
            else
                choices.Add((mob, rank));
        }
        return choices.OrderBy(c => c.Rank).ThenBy(c => c.Mob.Distance).Select(c => c.Mob).FirstOrDefault();
    }

    private void Skip(Creature mob, string why)
    {
        Skipped++;
        Note($"{mob.Species} · {why}", JournalKind.Skip);
    }

    private void NoTargets()
    {
        Idle += TimeSpan.FromSeconds(10);
        _idleStreak += TimeSpan.FromSeconds(10);
        if (Plan.Empty == EmptyZone.Stop || _idleStreak >= TimeSpan.FromMinutes(Plan.IdleMinutes))
        {
            Stop(Plan.Empty == EmptyZone.Stop ? "В зоне нет доступных целей" : "Достигнут предел простоя");
            return;
        }
        if (Plan.FollowRoute && Plan.Empty == EmptyZone.Move)
        {
            var points = HuntPlan.Names(Plan.Route);
            _routeIndex = (_routeIndex + 1) % points.Length;
            Note("Нет целей · следующая точка — " + points[_routeIndex], JournalKind.Empty);
        }
        else
            Note("Нет целей · ожидаю появления в зоне", JournalKind.Empty);
    }

    private void AdvanceHunt()
    {
        if (!HasRoom())
            return;
        if (_opponent is { } enemy)
        {
            _opponent = null;
            ConfirmKill(enemy);
            return;
        }
        if (_carcass is { } body)
        {
            Harvest(body);
            return;
        }
        if (OnlySkin)
        {
            NextCarcass();
            return;
        }
        if (_salvage.Remaining > 0)
        {
            AdvanceBags();
            if (Running && _salvage.Remaining == 0 && _afterLastKill)
                Stop("Цель достигнута · сбор завершён");
            return;
        }
        NextEncounter();
    }

    internal void ConfirmKill(Creature mob)
    {
        if (!First("kill", mob.Id))
            return;
        if (mob.Attacker)
        {
            Defenses++;
            Note($"Нападавший {mob.Species} побеждён · отдельно от цели", JournalKind.Success);
        }
        else
        {
            Kills++;
            _bySpecies[mob.Species] = _bySpecies.GetValueOrDefault(mob.Species) + 1;
            Note($"{mob.Species} · целевых убийств {Kills}", JournalKind.Success);
        }
        if (Plan.Loot)
            _carcass = mob;
        else
            AfterHarvest();
    }

    private void Harvest(Creature body)
    {
        if (!_looted)
        {
            if (!First("corpse", body.Id))
            {
                _carcass = null;
                return;
            }
            string? why = body.Zone != Plan.Zone || body.Distance > Plan.Radius ? "туша вне радиуса" :
                !HuntPlan.Names(Plan.Species).Contains(body.Species, StringComparer.OrdinalIgnoreCase)
                    && !body.Attacker ? "вид не выбран" :
                HuntPlan.Names(Plan.Exclude).Contains(body.Species, StringComparer.OrdinalIgnoreCase) ? "исключение профиля" :
                !body.Available ? "туша исчезла" : body.Busy ? "туша занята" :
                !body.Own && !Plan.AllowOther ? "чужая туша" : null;
            if (why != null)
            {
                Skip(body, why);
                AfterHarvest();
                return;
            }
            if (body.Own)
            {
                if (Loot % 20 == 0)
                    FreeSlots--;
                Loot++;
                Note($"{body.Species} · обычная добыча +1", JournalKind.Success);
                OfferDrop(body.Id);
            }
            else
                Note("Чужая доступная туша · добыча уже собрана");
            if (!OnlySkin && !Plan.Skin)
                AfterHarvest();
            else
                _looted = true;
            return;
        }

        if (OnlySkin && Plan.SkinExample == SkinExample.Interrupted && First("interruption", "fight"))
        {
            Note("Игрок снова в бою · приостановлен сбор туш");
            _carcass = body with { Busy = true };
            return;
        }
        if (OnlySkin && Plan.SkinExample == SkinExample.Retry && body.Id == "skin-1")
        {
            if (++_skinAttempts < Plan.MaxAttempts)
            {
                Note($"Попытка {_skinAttempts}/{Plan.MaxAttempts} · инструмент занят, повторно проверю тушу", JournalKind.Attempt);
                return;
            }
            Skip(body, "предел попыток снятия шкуры");
            AfterHarvest();
            return;
        }
        string? reason = !body.Available ? "туша исчезла" : body.Busy ? "повторная проверка · туша занята" :
            !body.Skill ? "не хватает навыка" : !body.Tool ? "нет инструмента" :
            body.Leather <= 0 ? "нет подтверждения результата" : null;
        if (reason != null)
            Skip(body, reason);
        else if (First("skin", body.Id))
        {
            FreeSlots -= (Leather + body.Leather + 19) / 20 - (Leather + 19) / 20;
            Skinned++;
            Leather += body.Leather;
            Note($"{body.Species} · снята шкура, кожа +{body.Leather}", JournalKind.Success);
        }
        AfterHarvest();
    }

    private void AfterHarvest()
    {
        _carcass = null;
        _skinAttempts = 0;
        _looted = false;
        if (OnlySkin ? Leather >= Plan.SkinGoal : Plan.Goal != HuntGoal.Minutes && HuntValue >= Plan.Amount)
        {
            if (_salvage.Remaining > 0 && FreeSlots > Plan.Reserve)
                _afterLastKill = true;
            else
                Stop("Цель достигнута · сбор завершён");
        }
        else
            HasRoom();
    }

    private void NextCarcass()
    {
        int i = ++_huntFrame;
        if (i > 6)
        {
            Stop("Доступные туши проверены");
            return;
        }
        var example = Plan.SkinExample;
        var body = new Creature("skin-" + Math.Min(5, i), "Волк", Plan.Zone,
            Busy: i == 2, Available: i != 4, Own: example != SkinExample.Foreign || i != 1,
            Skill: example != SkinExample.Skill, Tool: example != SkinExample.Tool, Leather: i == 3 ? 1 : 2);
        _carcass = body;
        Harvest(body);
    }

    private void NextEncounter()
    {
        int i = ++_huntFrame;
        var example = Plan.HuntExample;
        if (example == HuntExample.Empty) { NoTargets(); return; }
        if (i == 1 && example == HuntExample.FullBags)
        {
            FreeSlots = 0;
            HasRoom();
            return;
        }
        if (i == 1 && example == HuntExample.Foreign && Plan.Loot && Plan.Skin)
        {
            _carcass = new Creature("other", "Волк", Plan.Zone, Own: false);
            Harvest(_carcass);
            return;
        }
        if (i == 1 && example == HuntExample.Death)
        {
            Deaths++;
            Note("Персонаж погиб · бой прерван", JournalKind.Error);
            if (Deaths >= Plan.DeathLimit) Stop("Достигнут предел смертей");
            else Note("Возвращение подтверждено · поиск в зоне");
            return;
        }
        if (example is HuntExample.Route or HuntExample.TwoWolves)
        {
            if (i == 3)
            {
                BeginFight(new Creature("boar", "Кабан", Plan.Zone, Attacker: true));
                return;
            }
            if (i == 4)
            {
                if (_secondKill != null)
                    ConfirmKill(_secondKill);
                return;
            }
            if (i == 5 && example == HuntExample.TwoWolves)
            {
                Stop("Пример завершён · два волка и напавший кабан");
                return;
            }
        }
        if (Plan.FollowRoute)
        {
            var points = HuntPlan.Names(Plan.Route);
            Note("Точка маршрута · " + points[_routeIndex % points.Length]);
        }
        var wolf = new Creature($"wolf-{i}", "Волк", Plan.Zone);
        Creature[] nearby = example switch
        {
            HuntExample.Contested when i <= Plan.MaxAttempts + 1 => [
                wolf with { Busy = true }, wolf with { Id = "rock", Reachable = false }],
            HuntExample.Boundary when i == 1 => [wolf with { Zone = "За границей" },
                wolf with { Group = 5 }, wolf with { Elite = true }, wolf with { Distance = 600 }],
            _ => [wolf, new($"cat-{i}", "Рысь", Plan.Zone, 12), new($"boar-{i}", "Кабан", Plan.Zone, 15)]
        };
        var target = Choose(nearby);
        if (target == null) { NoTargets(); return; }
        if (!target.Reachable)
        {
            int count = _attempts[target.Id] = _attempts.GetValueOrDefault(target.Id) + 1;
            if (count >= Plan.MaxAttempts)
            {
                _deferUntil[target.Id] = Active + TimeSpan.FromMinutes(1);
                _attempts.Remove(target.Id);
                Skip(target, "предел попыток · пропуск на минуту");
            }
            else
                Skip(target, $"не удалось приблизиться · {count}/{Plan.MaxAttempts}");
            return;
        }
        _idleStreak = TimeSpan.Zero;
        if (Plan.FollowRoute)
            _routeIndex = (_routeIndex + 1) % HuntPlan.Names(Plan.Route).Length;
        if (i == 2)
            _secondKill = target;
        BeginFight(target);
    }

    private Creature? _secondKill;
    private void BeginFight(Creature enemy)
    {
        if (Review(new(enemy.Species, enemy.Attacker, enemy.Group)))
            _opponent = enemy;
    }
}
