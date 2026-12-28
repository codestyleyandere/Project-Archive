namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Вымышленное существо или туша со свойствами, необходимыми конкретному примеру.</summary>
internal sealed record Creature(string Id, string Species, string Zone, int Distance = 8,
    bool Busy = false, bool Available = true, bool Elite = false, int Group = 1,
    bool Attacker = false, bool Own = true, bool Skill = true, bool Tool = true,
    int Leather = 2, bool Reachable = true);

/// <summary>Обработка учебных встреч и добычи. Основной диспетчер шага находится в PveSession.</summary>
public sealed partial class PveSession
{
    // Временные условия маршрута и квеста учитываются без записи поверх сохранённой настройки.
    private HuntPlan Plan => _routeHunt ?? (Profile.UsesQuests
        ? Profile.Hunt with { Zone = Profile.Quest.Zone, Skin = Profile.Quest.Skin, Species = "Волк", Exclude = "" }
        : Profile.Hunt);
    // Режим ручного боя получает только готовые туши.
    private bool OnlySkin => Profile.Mode == PveMode.Skin;
    private readonly Dictionary<string, int> _bySpecies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _attempts = [];
    private readonly Dictionary<string, TimeSpan> _deferUntil = [];
    private Creature? _opponent, _carcass;
    private bool _looted;
    private int _huntFrame, _routeIndex, _skinAttempts;
    private TimeSpan _idleStreak;
    /// <summary>Зачтённые победы по целям без самообороны.</summary>
    public int Kills { get; private set; }
    /// <summary>Встречи, в которых персонаж защищался.</summary>
    public int Defenses { get; private set; }
    /// <summary>Число успешно обработанных туш, отдельно от количества кожи.</summary>
    public int Skinned { get; private set; }
    /// <summary>Число объяснённых отказов при проверке доступности.</summary>
    public int Skipped { get; private set; }
    /// <summary>Обычная добыча по подтверждённым событиям.</summary>
    public int Loot { get; private set; }
    /// <summary>Количество единиц кожи с обработанных туш.</summary>
    public int Leather { get; private set; }
    /// <summary>Смерти в примере, влияющие на предел продолжения.</summary>
    public int Deaths { get; private set; }
    /// <summary>Суммарное ожидание подходящей цели.</summary>
    public TimeSpan Idle { get; private set; }
    // Связываем числовую цель с соответствующим счётчиком результата.
    private int HuntValue => Plan.Goal switch
    {
        HuntGoal.Leather => Leather, HuntGoal.Loot => Loot, _ => Kills
    };

    // Не начинаем пример, если выбранный вид добычи отключён или исчерпан резерв.
    private void StartHunt()
    {
        if (!OnlySkin && ((Plan.Goal == HuntGoal.Leather && !Plan.Skin) ||
            (Plan.Goal is HuntGoal.Loot or HuntGoal.Leather && !Plan.Loot)))
            throw new InvalidDataException("Для цели по добыче включите сбор, а для кожи также снятие шкур.");
        if (HasRoom())
            Note($"{Plan.Zone} · {(_route?.Name ?? (OnlySkin ? "Сбор после боя игрока" : "Поиск целей"))} · {Goal}");
    }

    // Проверяем свободное место перед новым действием, сохраняя точную причину остановки.
    private bool HasRoom()
    {
        if (FreeSlots > Plan.Reserve)
            return true;
        Stop(FreeSlots == 0 ? "Сумки заполнены" : "Достигнут резерв мест в сумках");
        return false;
    }

    // Проверяем фильтры на исходных событиях примера независимо от желаемого результата.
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

    // Одна причина пропуска увеличивает счётчик и попадает в журнал.
    private void Skip(Creature mob, string why)
    {
        Skipped++;
        Note($"{mob.Species} · {why}", JournalKind.Skip);
    }

    // Отличаем суммарное ожидание от текущей серии пустых шагов.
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

    // Сначала завершаем начатый бой и сбор с туши, затем рассматриваем новую встречу.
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
        // На следующую точку идём только после обработки предыдущей цели и добычи.
        if (_route != null)
            AdvanceRoute(_route);
        else
            NextEncounter();
    }

    // Повторное сообщение о победе не должно менять счётчики или создавать вторую тушу.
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
            if (_route != null && _waypoint >= 0 && _route.Points[_waypoint].Action == WaypointAction.Boss)
                _bosses++;
            _bySpecies[mob.Species] = _bySpecies.GetValueOrDefault(mob.Species) + 1;
            if (Profile.Combined)
                GainExperience("kill-" + mob.Id, 200);
            Note($"{mob.Species} · целевых убийств {Kills}", JournalKind.Success);
        }
        if (Plan.Loot)
            _carcass = mob;
        else
            AfterHarvest();
    }

    // Разделяем обычную добычу, ткань и снятие шкур. При повторной попытке уже собранное не начисляется.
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
                _route == null && !HuntPlan.Names(Plan.Species).Contains(body.Species, StringComparer.OrdinalIgnoreCase)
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
                // Одна проверенная туша даёт одну запись добычи. Ткань занимает места
                // по размеру стека, поэтому прибавка материала может быть больше единицы.
                Loot++;
                if (Profile.Mode == PveMode.ClothRoute)
                {
                    int units = _route!.Units;
                    FreeSlots -= (Cloth + units + 19) / 20 - (Cloth + 19) / 20;
                    Cloth += units;
                    Note($"{body.Species} · {_route.Material} +{units} · всего {Cloth}", JournalKind.Success);
                }
                else
                {
                    if ((Loot - 1) % 20 == 0) FreeSlots--;
                    Note($"{body.Species} · обычная добыча +1", JournalKind.Success);
                }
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
            string material = Profile.Mode == PveMode.SkinRoute ? _route!.Material : "кожа";
            Note($"{body.Species} · снята шкура, {material} +{body.Leather}", JournalKind.Success);
        }
        AfterHarvest();
    }

    // Очищаем состояние туши. Перед остановкой по цели учитываем оставшуюся обработку вещей.
    private void AfterHarvest()
    {
        _carcass = null;
        _skinAttempts = 0;
        _looted = false;
        if (Profile.UsesQuests)
        {
            HasRoom();
            return;
        }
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

    // Готовим следующую тушу выбранного сценария ручного сбора.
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

    // Подставляем очередной учебный пример, включая отсутствие целей и занятые объекты.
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
    // Сохраняем противника для отдельного шага подтверждения боя.
    private void BeginFight(Creature enemy, bool boss = false)
    {
        if (Review(new(enemy.Species, enemy.Attacker, enemy.Group, boss)))
            _opponent = enemy;
    }
}
