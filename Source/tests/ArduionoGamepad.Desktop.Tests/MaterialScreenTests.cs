using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Портняжное дело, оба режима шкур и разрешения для распыления в одном окне.</summary>
public sealed class MaterialScreenTests
{
    /// <summary>
    /// Шкуры и ткань используют собственные пути и не теряют их при смене боевого режима и повторном запуске.
    /// </summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void FabricAndLeatherRoutesSurviveReopenSeparatelyFromCombat(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        root.Press("mode.ClothRoute");
        root.Press("tab.Settings");
        root.Find<TextBox>("route.name").Text = "Шёлк · редут";
        root.Find<TextBox>("route.material").Text = "Шёлковая ткань";
        root.Find<TextBox>("route.units").Text = "4";
        root.Capture("craft-cloth-options");
        root.Press("pve.save");
        root.Press("pve.run");
        root.Press("pve.fast");
        Assert.Equal("12 шт.", root.Find<TextBlock>("pve.material").Text);
        root.Capture("craft-cloth");
        root.Press("mode.Skin");
        Assert.Equal("После боя игрока", root.Find<ComboBox>("skin.method").SelectedItem);
        root.Choose("skin.method", 1);
        root.Press("tab.Settings");
        root.Find<TextBox>("route.name").Text = "Хищники";
        root.Press("pve.save");
        root.Press("pve.run");
        root.Press("tab.Journal");
        root.Press("pve.fast");
        root.Press("tab.Overview");
        Assert.Equal("6 шт.", root.Find<TextBlock>("pve.material").Text);
        Assert.Equal("3", root.Find<TextBlock>("pve.skinned").Text);
        root.Capture("craft-leather");
        var next = Open(home, width, height);
        next.Press("mode.Skin");
        Assert.Equal(1, next.Find<ComboBox>("skin.method").SelectedIndex);
        Assert.Equal("Хищники", next.Find<ComboBox>("route.choice").SelectedItem);
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        next.Choose("skin.method", 0);
        next.Press("pve.run");
        next.Press("pve.fast");
        Assert.Equal("3 / 5", next.Find<TextBlock>("pve.skins").Text);
        next.Press("mode.ClothRoute");
        Assert.Equal("Шёлк · редут", next.Find<ComboBox>("route.choice").SelectedItem);
        next.Press("tab.Pve");
        Assert.Equal("Фарм выбранных мобов", next.Find<ComboBox>("pve.mode").SelectedItem);
    });

    /// <summary>Явное имя не снимает фильтр качества и защиту. Последняя ручная правка сохраняется.</summary>
    [Fact]
    public void AllowedNamesStillRespectQualityAndProtectionAndManualEditsWin() => Run(home =>
    {
        var root = Open(home, 860, 860);
        root.Press("mode.Disenchant");
        root.Choose("pve.salvage", (int)SalvageMode.Batch);
        root.Press("salvage.choose");
        root.Choose("salvage.pick.Ночная накидка", 1);
        root.Choose("salvage.pick.Кольцо стража", 1);
        root.Choose("salvage.pick.Лесной меч", 2);
        Assert.Contains("Лесной меч", root.Find<TextBox>("pve.field.never").Text);
        root.Capture("craft-filter");
        root.Press("pve.save");
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        Assert.False(root.Find<CheckBox>("pve.item.3").IsEnabled);
        Assert.False(root.Find<CheckBox>("pve.item.4").IsEnabled);
        var next = Open(home, 640, 885);
        next.Press("mode.Disenchant");
        Assert.Contains("Лесной меч", next.Find<TextBlock>("pve.denied").Text);
        next.Press("salvage.choose");
        next.Find<TextBox>("pve.field.never").Text = "";
        Assert.Equal(0, next.Find<ComboBox>("salvage.pick.Лесной меч").SelectedIndex);
        next.Choose("salvage.pick.Лесной меч", 1);
        next.Press("pve.save");
        Assert.True(next.Find<Button>("pve.run").IsEnabled);
        Assert.Equal("2 / 6", next.Find<TextBlock>("pve.selected").Text);
    });
}
