using ArduionoGamepad.Core.Logic.Pve;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Материалы появляются только после нужного шага и никогда не смешиваются.</summary>
public sealed class MaterialRouteTests
{
    /// <summary>Три учебных боя дают только заданный материал.</summary>
    [Theory]
    [InlineData(PveMode.ClothRoute)]
    [InlineData(PveMode.SkinRoute)]
    public void ThreeFightsGiveOnlyTheConfiguredMaterial(PveMode mode)
    {
        var plan = new PveProfile("Лира", "Бой", "Пример") { Mode = mode };
        var path = plan.Routes.Active! with { Units = 3, Repeats = 2 };
        var run = PveSession.Training(plan.WithRoutes(plan.Routes.Save(path, false, false)), DuelFixture.Victory);
        run.Step();
        Assert.Equal(0, run.Cloth + run.Leather);
        run.PlayToDecision();
        Assert.Equal("2/2", run.Progress);
        Assert.Equal(6, run.Kills);
        Assert.Equal(6, run.Loot);
        Assert.Equal(mode == PveMode.ClothRoute ? 18 : 0, run.Report!.Totals.Cloth);
        Assert.Equal(mode == PveMode.SkinRoute ? 18 : 0, run.Report.Totals.Leather);
        Assert.Equal(mode == PveMode.SkinRoute ? 6 : 0, run.Skinned);
        Assert.Equal(6, run.Log.Count(line => line.Text.Contains(path.Material)));
    }

    /// <summary>Смена типа или отключение обязательного сбора нарушает условия маршрута.</summary>
    [Theory]
    [InlineData(PveMode.ClothRoute)]
    [InlineData(PveMode.SkinRoute)]
    public void ChangingTheTypeOrDisablingTheRequiredGatheringIsRejected(PveMode mode)
    {
        var plan = new PveProfile("Лира", "Бой", "Пример") { Mode = mode };
        var book = plan.Routes;
        var route = book.Active!;
        void Invalid(FarmRoute bad) => Assert.Throws<InvalidDataException>(() =>
            plan.WithRoutes(book with { Items = [bad] }).Check());
        Invalid(route with { Loot = false });
        Invalid(route with { Skin = !route.Skin });
        Invalid(route with { Material = "" });
        Invalid(route with { Units = 0 });
        Invalid(route with { Units = 21 });
    }
}
