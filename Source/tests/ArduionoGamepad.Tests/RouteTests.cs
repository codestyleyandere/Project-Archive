using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Проверки учебных маршрутов без WPF, файла клиента и устройств ввода.</summary>
public sealed class RouteTests
{
    private static readonly PveProfile Mobs = new("Рина", "Защита", "Одна цель") { Mode = PveMode.MobRoute };
    private static readonly PveProfile Dungeon = Mobs with { Mode = PveMode.DungeonRoute };

    // Изменения в тестах возвращают копию. Каждая проверка начинает с неизменного примера.
    private static PveProfile Change(PveProfile profile, Func<FarmRoute, FarmRoute> change)
    {
        var routes = profile.Routes;
        return profile.WithRoutes(routes.Save(change(routes.Active!), false, profile.Mode == PveMode.DungeonRoute));
    }

    /// <summary>Прежний маршрут сохраняет порядок, в том числе повторные точки.</summary>
    [Fact]
    public void OldRouteRetainsOrderAndRepeatedLocations()
    {
        var profile = Mobs with { Hunt = new() { Route = "Вход, Овраг, Вход", Species = "Волк, Кабан", Exclude = "Волк" } };
        var points = profile.Routes.Active!.Points;
        Assert.Equal(["Вход", "Овраг", "Вход"], points.Select(p => p.Label));
        Assert.All(points, p => Assert.Equal("Кабан", p.Enemy));
        Assert.Null(profile.MobRoutes);
        Assert.True(PveReadiness.Inspect(profile, RuleAvailability.Ready).CanStart);
    }

    /// <summary>Оба списка сохраняются независимо для персонажей и специализаций.</summary>
    [Fact]
    public void EditingBothListsSurvivesReopenAndDoesNotCrossCharactersOrSpecs()
    {
        string home = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var book = Mobs.Routes;
            var copy = book.Active! with { Name = "Кабаны", Area = "Река", Repeats = 3 };
            var mobs = Mobs.WithRoutes(book.Save(copy, true, false));
            var dungeon = mobs with { Mode = PveMode.DungeonRoute };
            var store = new PveStore(home);
            store.Save(Change(dungeon, route => route with { Name = "Четвёртый зал" }));
            var reopened = new PveStore(home);
            var profile = reopened.Load("Рина", "Защита", null);
            Assert.Equal("Четвёртый зал", profile.Routes.Active!.Name);
            Assert.Equal("Кабаны", profile.MobRoutes!.Active!.Name);
            Assert.Equal(3, profile.MobRoutes.Active.Repeats);
            Assert.Equal(2, profile.MobRoutes.Items.Length);
            Assert.Null(reopened.Load("Рина", "Свет", null).MobRoutes);
            Assert.Null(reopened.Load("Яр", "Защита", null).DungeonRoutes);
            reopened.Save(profile.WithRoutes(profile.Routes.RemoveSelected()));
            var empty = new PveStore(home).Load("Рина", "Защита", null);
            Assert.Null(empty.Routes.Active);
            Assert.False(PveReadiness.Inspect(empty, RuleAvailability.Ready).CanStart);
            Assert.Throws<InvalidDataException>(() => PveSession.Training(empty, DuelFixture.Victory));
        }
        finally
        {
            if (Directory.Exists(home)) Directory.Delete(home, true);
        }
    }

    /// <summary>Неверное изменение оставляет прежний путь на диске.</summary>
    [Fact]
    public void InvalidEditsDoNotReplaceTheSavedPath()
    {
        var book = Mobs.Routes;
        var path = book.Active!;
        void Invalid(FarmRoute value) => Assert.Throws<InvalidDataException>(() => book.Save(value, false, false));
        Invalid(path with { Name = " " });
        Invalid(path with { Points = [] });
        Invalid(path with { Points = [path.Points[0], path.Points[1] with { X = -1 }] });
        Invalid(path with { Points = [path.Points[0], path.Points[1] with { Enemy = "" }] });
        Invalid(path with { Repeats = 21 });
        Invalid(path with { Skin = true, Loot = false });
        Invalid(path with { Points = [new("Вход", 0, 0, WaypointAction.Travel), new("Выход", 1, 1, WaypointAction.Travel)] });
        Invalid(Dungeon.Routes.Active!);
        Assert.Throws<InvalidDataException>(() => book.Save(path with { Name = " ЛЕСНОЙ КРУГ " }, true, false));
        Assert.Throws<InvalidDataException>(() => Dungeon.Routes.Save(path, false, true));
        Assert.Throws<InvalidDataException>(() => Mobs.WithRoutes(book with { Selected = -1 }).Check());
        Assert.Single(book.Items);
        Assert.Same(path, book.Active);
    }

    /// <summary>На новом круге перемещение, бой и сбор получают новые идентификаторы.</summary>
    [Fact]
    public void MovesThenFightsThenLootsAndRepeatsWithNewIdentifiers()
    {
        var profile = Change(Mobs, r => r with { Repeats = 2, Skin = true });
        var run = PveSession.Training(profile, DuelFixture.Victory);
        run.Step();
        Assert.Equal(1, run.RouteStatus!.Position);
        Assert.Equal(0, run.Kills);
        run.Step();
        Assert.Equal(0, run.Kills);
        run.Step();
        Assert.Equal(1, run.Kills);
        Assert.Equal(0, run.Loot);
        run.PlayToDecision();
        Assert.Equal(6, run.Kills);
        Assert.Equal(6, run.Skinned);
        Assert.Equal(6, run.Loot);
        Assert.Equal(12, run.Leather);
        Assert.Equal("2/2", run.Progress);
        Assert.Equal(0, run.CompletedTrips);
        Assert.Equal("Ручей", run.Report!.Totals.Route!.Place);
        Assert.Equal(2, run.RouteStatus.Finished);
        Assert.Equal(3, run.Profile.Hunt.Amount);
        Assert.Single(run.Log, item => item.Kind == JournalKind.Stop);
    }

    /// <summary>Оба похода требуют всех боссов, очередь для маршрута не нужна.</summary>
    [Fact]
    public void VisitsEveryBossBeforeCountingTwoTripsWithoutQueue()
    {
        var profile = Change(Dungeon, route => route with
        {
            Repeats = 2, Points = route.Points.Insert(2, new("Балкон", 39, 52, WaypointAction.Boss, "Маг"))
        });
        var encounters = new List<Encounter>();
        var run = PveSession.Training(profile, enemy => { encounters.Add(enemy); return DuelFixture.Victory(enemy); });
        run.PlayToDecision();
        Assert.Equal(8, run.Kills);
        Assert.Equal(8, run.Loot);
        Assert.Equal(0, run.Skinned);
        Assert.Equal(4, encounters.Count(e => e.Boss));
        Assert.Equal(4, run.RouteStatus!.Bosses);
        Assert.Equal(2, run.CompletedTrips);
        Assert.Equal(0, run.DungeonResults.Registrations);
        Assert.Equal("2/2", run.Progress);
        Assert.DoesNotContain(run.Log, line => line.Text.Contains("Приглашение"));
    }

    /// <summary>Пауза до выхода не засчитывает поход, остановка завершает сеанс.</summary>
    [Fact]
    public void PausingBeforeExitDoesNotAddATripAndStopIsFinal()
    {
        var run = PveSession.Training(Dungeon, DuelFixture.Victory);
        for (int i = 0; i < 50 && run.RouteStatus!.Place != "Выход"; i++) run.Step();
        Assert.Equal("Выход", run.RouteStatus!.Place);
        Assert.Equal(1, run.RouteStatus.Bosses);
        run.Pause();
        var elapsed = run.Active;
        run.PlayToDecision();
        Assert.Equal(elapsed, run.Active);
        Assert.Equal(0, run.CompletedTrips);
        var report = run.Stop();
        run.Resume();
        run.Step();
        Assert.Same(report, run.Stop());
        Assert.Equal(0, run.RouteStatus.Finished);
        Assert.Equal(0, run.CompletedTrips);
    }

    /// <summary>Завершение после круга сохраняет добычу и после паузы.</summary>
    [Fact]
    public void PauseThenFinishAfterCurrentLapKeepsItsLoot()
    {
        var profile = Change(Dungeon, path => path with { Repeats = 5 });
        var run = PveSession.Training(profile, DuelFixture.Victory);
        run.Step();
        run.Pause();
        run.Resume();
        run.FinishRouteAfterLap();
        run.FinishRouteAfterLap();
        run.PlayToDecision();
        Assert.Equal("1/5", run.Progress);
        Assert.Equal(3, run.Loot);
        Assert.Equal(1, run.CompletedTrips);
        Assert.Single(run.Log, line => line.Text.Contains("Повтор выключен"));
    }

    /// <summary>Без урона по боссу нет продвижения и награды.</summary>
    [Fact]
    public void MissingDamageOnBossCannotGiveRewardsOrAdvanceTheRoute()
    {
        var run = PveSession.Training(Dungeon, e => e.Boss ?
            new("Щит", 85, 85, 1, TimeSpan.FromSeconds(1.5), "Нет урона") : DuelFixture.Victory(e));
        run.PlayToDecision();
        Assert.Equal(2, run.Kills);
        Assert.Equal(2, run.Loot);
        Assert.Equal(0, run.CompletedTrips);
        Assert.Equal(0, run.RouteStatus!.Bosses);
        Assert.Equal("Алтарь", run.RouteStatus.Place);
        Assert.Contains("победы нет", run.Current);
    }

    /// <summary>Лимит времени или места может прервать путь до завершения.</summary>
    [Fact]
    public void TimeAndBagLimitsInterruptAnUnfinishedPath()
    {
        var timed = PveSession.Training(Change(Mobs, r => r with { Minutes = 1 }), DuelFixture.Victory);
        timed.PlayToDecision();
        Assert.Equal(TimeSpan.FromMinutes(1), timed.Active);
        Assert.Equal(0, timed.RouteStatus!.Finished);
        var full = Mobs with { Hunt = new() { FreeSlots = 3, Reserve = 2 } };
        var run = PveSession.Training(full, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(1, run.Kills);
        Assert.Equal(1, run.Loot);
        Assert.Equal(0, run.Skinned);
        Assert.Contains("резерв", run.Current);
        Assert.Equal(0, run.RouteStatus!.Finished);
    }

    /// <summary>На смешанном пути учитываются исключения и только новая добыча.</summary>
    [Fact]
    public void MixedPointsRespectExclusionsAndProcessOnlyNewDrops()
    {
        var staged = Change(Mobs, r => r with
        {
            Points = [new("Вход", 0, 0, WaypointAction.Travel),
                new("Лес", 24, 48, WaypointAction.Fight, "Волк"),
                new("Овраг", 50, 100, WaypointAction.Fight, "Рысь")]
        });
        var plan = staged with { Hunt = new() { Exclude = "Волк" }, Salvage = new() { Mode = SalvageMode.Fresh } };
        var run = PveSession.Training(plan, DuelFixture.Victory);
        run.PlayToDecision();
        Assert.Equal(1, run.Skipped);
        Assert.Equal(1, run.Totals.BySpecies["Рысь"]);
        Assert.Equal(1, run.Disenchanted);
        Assert.Equal(1, run.RouteStatus!.Finished);
        var conflict = plan with { Hunt = new() { Exclude = "Волк, Рысь" } };
        Assert.False(PveReadiness.Inspect(conflict, RuleAvailability.Ready).CanStart);
    }
}
