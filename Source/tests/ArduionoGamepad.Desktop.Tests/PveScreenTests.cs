using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Полный путь от настройки локального PvE до итогового отчёта.</summary>
public class PveScreenTests
{
    /// <summary>Проверяем управление таймером, запись результата и повторное открытие без автоматического старта.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void LocalControlsTimersReportsAndReopen(int width, int height) => Run(home =>
    {
        var screen = OpenWithSimulator(home, width, height);
        screen.Press("tab.Pve");
        Assert.Equal("Остановлено", screen.Find<TextBlock>("pve.state").Text);
        screen.Capture("pve-hunt");
        screen.Press("pve.edit");
        screen.Capture("pve-settings");
        screen.Find<TextBox>("pve.field.zone").Text = "Северный склон · берёзовая роща у реки";
        screen.Find<TextBox>("pve.field.radius").Text = "-1";
        screen.Press("pve.save");
        Assert.Contains("Радиус", screen.Find<TextBlock>("pve.form.error").Text);
        screen.Find<TextBox>("pve.field.radius").Text = "45";
        screen.Press("pve.save");
        screen.Choose("pve.example", 1);
        screen.Press("pve.run");
        screen.Press("pve.step");
        Assert.Contains("Обычная атака", screen.Find<TextBlock>("pve.current").Text);
        screen.Press("tab.Simulator");
        screen.Press("pve.run");
        Assert.Equal("На паузе", screen.Find<TextBlock>("pve.state").Text);
        screen.Press("tab.Pve");
        Assert.False(screen.Find<Button>("pve.step").IsEnabled);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("2/3", screen.Find<TextBlock>("pve.progress").Text);
        Assert.Contains("Волк ×2 / 1", screen.Find<TextBlock>("pve.kills").Text);
        Assert.Contains(All<TextBlock>(screen.Find<StackPanel>("pve.log")), e => e.Text.Contains("Защита"));
        screen.Capture("pve-wolves");
        screen.Press("tab.Professions");
        screen.Press("mode.Skin");
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("3 / 5", screen.Find<TextBlock>("pve.skins").Text);
        Assert.Equal("3 / 2", screen.Find<TextBlock>("pve.loot").Text);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(home, "Reports"), "pve-*.json").Length);
        screen.Capture("craft-skins");
        var next = Open(home, width, height);
        next.Press("tab.Pve");
        Assert.Equal("Фарм выбранных мобов", next.Find<ComboBox>("pve.mode").SelectedItem);
        next.Press("tab.Professions");
        next.Press("mode.Skin");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        next.Press("tab.Settings");
        Assert.Equal("45", next.Find<TextBox>("pve.field.radius").Text);
        next.Press("pve.cancel");
        next.Press("pve.run");
        next.Press("pve.stop");
        Assert.False(next.Find<Button>("pve.fast").IsEnabled);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(home, "Reports"), "pve-*.json").Length);
    });

    /// <summary>Замена персонажа останавливает пример. Удалённую ротацию требуется выбрать заново.</summary>
    [Fact]
    public void SwitchingCharacterStopsRunAndDeletedRotationRequiresChoice() => Run(home =>
    {
        var store = new RotationStore(home);
        var lib = store.Load("Альдор");
        store.Save(lib.Open("Эльза", "Свет") with { Current = 0 });
        var screen = Open(home, 860, 860);
        screen.Press("tab.Pve");
        screen.Press("pve.run");
        screen.Choose("pve.profile", 1);
        Assert.Equal("Остановлено", screen.Find<TextBlock>("pve.state").Text);
        Assert.False(screen.Find<Button>("pve.run").IsEnabled);
        Assert.Single(Directory.GetFiles(Path.Combine(home, "Reports")));
        screen.Choose("pve.profile", 0);
        var file = new PveStore(home);
        file.Save(file.Load("Альдор", "Воздаяние", null) with { Rotation = "Удалённая" });
        var next = Open(home);
        next.Press("tab.Pve");
        Assert.Contains("не найдена", next.Find<TextBlock>("pve.missing").Text);
        Assert.False(next.Find<Button>("pve.run").IsEnabled);
        next.Choose("pve.rotation", 0);
        Assert.True(next.Find<Button>("pve.run").IsEnabled);
    });
}
