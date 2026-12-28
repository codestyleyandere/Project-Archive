using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Имитация действий в окне, включая черновик, возврат с другой вкладки и повторный запуск EXE.</summary>
public sealed class RouteScreenTests
{
    /// <summary>Записываем условные точки мышью, редактируем путь и проигрываем после повторного открытия.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void RecordEditReopenAndPlayAMobRoute(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        root.Press("tab.Pve");
        root.ChooseCombat(PveMode.MobRoute);
        root.Capture("route-start");
        root.Press("route.new");
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        root.Find<TextBox>("route.name").Text = "Круг за мостом";
        root.Find<TextBox>("route.area").Text = "Лесная опушка";
        root.Find<TextBox>("route.laps").Text = "2";
        root.Press("route.skin");
        var map = root.Find<RouteDiagram>("route.canvas");
        Assert.Equal(-1, map.SelectOrAdd(new Point(17, 17)));
        Layout(root);
        root.Find<TextBox>("route.point.name").Text = "У реки";
        root.Find<TextBox>("route.point.enemy").Text = "Барсук";
        Assert.Equal(0, map.SelectOrAdd(new Point(17, 17)));
        root.Press("pve.save");
        Assert.Contains("от 2 до", root.Find<TextBlock>("pve.form.error").Text);
        root.Choose("route.new.kind", (int)WaypointAction.Travel);
        map.SelectOrAdd(new Point(map.ActualWidth * 0.5, map.ActualHeight * 0.85));
        Layout(root);
        root.Find<TextBox>("route.point.name").Text = "Мост";
        root.Press("route.up");
        root.Press("route.add");
        root.Press("route.remove");
        root.Press("route.row.0");
        Assert.Equal("Мост", root.Find<TextBox>("route.point.name").Text);
        root.Choose("route.new.kind", (int)WaypointAction.Fight);
        map.SelectOrAdd(new Point(map.ActualWidth - 17, 38));
        Layout(root);
        root.Find<TextBox>("route.point.name").Text = "Опушка";
        root.Find<TextBox>("route.point.enemy").Text = "Волк";
        root.Press("tab.Rotations");
        root.Press("tab.Pve");
        Assert.Equal("Круг за мостом", root.Find<TextBox>("route.name").Text);
        root.Capture("route-record");
        root.Press("pve.save");
        Assert.Equal("Круг за мостом", root.Find<ComboBox>("route.choice").SelectedItem);
        root.Press("route.copy");
        root.Find<TextBox>("route.name").Text = "Круг за мостом";
        root.Press("pve.save");
        Assert.Contains("уже есть", root.Find<TextBlock>("pve.form.error").Text);
        root.Find<TextBox>("route.name").Text = "Дополнительный";
        root.Press("pve.save");
        root.Press("route.delete");
        root.Press("route.keep");
        Assert.Equal(3, root.Find<ComboBox>("route.choice").Items.Count);
        root.Press("route.delete");
        root.Press("route.confirm");
        Assert.Equal(2, root.Find<ComboBox>("route.choice").Items.Count);

        var next = Open(home, width, height);
        next.Press("tab.Pve");
        Assert.Equal("Круг за мостом", next.Find<ComboBox>("route.choice").SelectedItem);
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        next.Press("pve.run");
        next.Press("pve.step");
        Assert.Contains("Мост", next.Find<TextBlock>("pve.waypoint").Text);
        next.Press("pve.run");
        Assert.False(next.Find<ComboBox>("route.choice").IsEnabled);
        Assert.False(next.Find<Button>("pve.edit").IsEnabled);
        next.Press("pve.run");
        next.Press("pve.step");
        next.Capture("route-mobs");
        next.Press("pve.fast");
        Assert.Equal("2/2", next.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("4 / 4", next.Find<TextBlock>("pve.routeKills").Text);
        Assert.Equal("4 / 8", next.Find<TextBlock>("pve.skins").Text);
        var saved = new PveStore(home).Load("Альдор", "Воздаяние", null).Routes.Active!;
        Assert.Equal("Лесная опушка", saved.Area);
        Assert.Equal("Мост", saved.Points[0].Label);
        Assert.Equal("Барсук", saved.Points[1].Enemy);
        Assert.Equal(0, saved.Points[1].X);
        Assert.Equal(100, saved.Points[2].X);
    });

    /// <summary>Проверяем обязательную точку босса и прекращение повторов после первого прохождения.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void DungeonRequiresBossAndCanStopAfterOneOfSeveralPasses(int width, int height) => Run(home =>
    {
        var root = Open(home, width, height);
        root.Press("tab.Pve");
        root.ChooseCombat(PveMode.DungeonRoute);
        root.Capture("route-dungeon");
        root.Press("pve.edit");
        root.Find<TextBox>("route.laps").Text = "4";
        root.Press("route.row.3");
        root.Choose("route.point.kind", (int)WaypointAction.Fight);
        root.Press("pve.save");
        Assert.Contains("Босс", root.Find<TextBlock>("pve.form.error").Text);
        root.Choose("route.point.kind", (int)WaypointAction.Boss);
        root.Find<TextBox>("route.point.enemy").Text = "Хранитель зала";
        root.Press("pve.save");
        root.Press("pve.run");
        root.Press("route.finish");
        root.Press("pve.fast");
        Assert.Equal("1/4", root.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("1", root.Find<TextBlock>("pve.bosses").Text);
        Assert.Contains(All<TextBlock>(root.Find<StackPanel>("pve.log")), e => e.Text.Contains("Хранитель зала"));
        root.Capture("route-dungeon-finished");
        root.Press("route.delete");
        root.Press("route.confirm");
        Assert.False(root.Find<Button>("pve.run").IsEnabled);
        Assert.Empty(root.Find<ComboBox>("route.choice").Items);
        root.Press("pve.fix.Route");
        root.Press("pve.cancel");
        root.Press("route.example");
        Assert.True(root.Find<Button>("pve.run").IsEnabled);
    });
}
