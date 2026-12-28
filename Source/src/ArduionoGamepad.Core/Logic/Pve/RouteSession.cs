namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Состояние для панели и отчёта. Номер точки равен нулю до первого перехода.</summary>
public sealed record RouteProgress(int Lap, int Finished, int Position, string Place, int Bosses, bool FinishRequested);

/// <summary>
/// Воспроизведение пользовательского маршрута. Входом служат только точки локальной схемы.
/// Один вызов Step выполняет один переход, бой или подтверждение результата.
/// </summary>
public sealed partial class PveSession
{
    private FarmRoute? _route;
    private HuntPlan? _routeHunt;
    private int _waypoint = -1;
    private int _finishedLaps, _bosses;
    private bool _atEncounter, _finishRoute;

    /// <summary>Ткань появляется только при подтверждённом сборе. Переходы и попытки боя её не дают.</summary>
    public int Cloth { get; private set; }

    /// <summary>Последняя точка остаётся видна после паузы, остановки и окончания пути.</summary>
    public RouteProgress? RouteStatus => _route == null ? null :
        new(Math.Min(_finishedLaps + 1, _route.Repeats), _finishedLaps, _waypoint + 1,
            _waypoint < 0 ? "Старт" : _route.Points[_waypoint].Label, _bosses, _finishRoute);

    /// <summary>Не начинает следующий круг. Текущая точка, добыча и остаток пути обрабатываются как обычно.</summary>
    public void FinishRouteAfterLap()
    {
        if (!Running || _route == null || _finishRoute)
            return;
        _finishRoute = true;
        Note("Повтор выключен · завершу текущий маршрут");
    }

    /// <summary>
    /// Берём копию лимитов охоты. Цель обычного фарма не прерывает маршрут после трёх мобов.
    /// Именные противники подземелья независимы от списка зверей в открытой зоне.
    /// </summary>
    private void PrepareRoute()
    {
        _route = Profile.Routes.Active ?? throw new InvalidDataException("Сначала запишите маршрут.");
        _routeHunt = Profile.Hunt with
        {
            Goal = HuntGoal.Minutes, Minutes = _route.Minutes, Zone = _route.Area,
            Loot = _route.Loot, Skin = _route.Skin,
            Exclude = Profile.Mode is PveMode.DungeonRoute or PveMode.ClothRoute ? "" : Profile.Hunt.Exclude
        };
    }

    /// <summary>
    /// Вызывается из AdvanceHunt только после завершения предыдущего боя и сбора.
    /// Прибытие на точку само по себе не даёт победы. Бой происходит на следующем шаге.
    /// </summary>
    private void AdvanceRoute(FarmRoute route)
    {
        if (_atEncounter)
        {
            _atEncounter = false;
            FightAtWaypoint(route.Points[_waypoint]);
            return;
        }
        if (_waypoint + 1 == route.Points.Length)
        {
            FinishLap(route);
            if (!Running)
                return;
            _waypoint = -1;
        }
        var point = route.Points[++_waypoint];
        _atEncounter = point.Action != WaypointAction.Travel;
        string lap = Profile.Mode == PveMode.DungeonRoute ? "Поход" : "Круг";
        Note($"{lap} {_finishedLaps + 1}/{route.Repeats} · точка {_waypoint + 1}/{route.Points.Length} · {point.Label}");
    }

    /// <summary>Идентификатор встречи уникален даже при возврате в то же место на новом круге.</summary>
    private void FightAtWaypoint(Waypoint point)
    {
        string id = $"route-{_finishedLaps + 1}-{_waypoint + 1}";
        int leather = Profile.Mode == PveMode.SkinRoute ? _route!.Units : 2;
        var enemy = new Creature(id, point.Enemy, Plan.Zone, Distance: 0, Leather: leather);
        if (HuntPlan.Names(Plan.Exclude).Contains(enemy.Species, StringComparer.OrdinalIgnoreCase))
        {
            Skip(enemy, "исключение профиля");
            return;
        }
        BeginFight(enemy, point.Action == WaypointAction.Boss);
    }

    /// <summary>
    /// Прохождение засчитывается только после последнего шага со всеми подтверждёнными боссами.
    /// При остановке во время боя или перед выходом неполное прохождение не прибавляется.
    /// </summary>
    private void FinishLap(FarmRoute route)
    {
        bool dungeon = Profile.Mode == PveMode.DungeonRoute;
        if (dungeon)
        {
            int required = route.Points.Count(p => p.Action == WaypointAction.Boss) * (_finishedLaps + 1);
            if (_bosses != required)
            {
                Stop("Не подтверждены все боссы · подземелье не засчитано");
                return;
            }
            CompletedTrips++;
        }
        _finishedLaps++;
        Note($"{(dungeon ? "Подземелье пройдено" : "Круг завершён")} · {Progress}", JournalKind.Success);
        if (_finishRoute || _finishedLaps >= route.Repeats)
            Stop($"{(_finishRoute ? "Повтор отключён" : "Маршрут завершён")} · {Progress}");
    }
}
