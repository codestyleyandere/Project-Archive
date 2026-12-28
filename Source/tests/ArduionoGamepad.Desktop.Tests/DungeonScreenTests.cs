using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Проверка интерфейса ожидания группы и поддерживаемого похода.</summary>
public sealed class DungeonScreenTests
{
    /// <summary>Разделяем ручное решение после очереди и демонстрационную карту для роли бойца.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void OnlyQueueManualPromptAndOneFighterMap(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pve");
        screen.ChooseCombat(PveMode.Queue);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("Жду решения", screen.Find<TextBlock>("pve.state").Text);
        Assert.Equal("1 / 0", screen.Find<TextBlock>("pve.expired").Text);
        screen.Capture("pve-invitation");
        screen.Press("pve.dungeon.accept");
        screen.Press("pve.dungeon.finish");
        screen.Press("pve.fast");
        Assert.Equal("1/2", screen.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("Остановлено", screen.Find<TextBlock>("pve.state").Text);
        screen.Press("pve.edit");
        screen.Press("pve.field.mine");
        screen.Press("pve.save");
        Assert.Contains("хотя бы одно", screen.Find<TextBlock>("pve.form.error").Text);
        screen.Press("pve.field.mine");
        Assert.Equal(Visibility.Collapsed, screen.Find<TextBlock>("pve.form.error").Visibility);
        screen.Press("pve.field.accept");
        screen.Capture("pve-dungeon-options");
        screen.Press("pve.save");
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("2/2", screen.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("4", screen.Find<TextBlock>("pve.registrations").Text);
        screen.Capture("pve-queue");
        screen.ChooseCombat(PveMode.Dungeon);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("2/2", screen.Find<TextBlock>("pve.progress").Text);
        Assert.Equal("0 / 2", screen.Find<TextBlock>("pve.interrupted").Text);
        Assert.Contains(All<TextBlock>(screen.Find<StackPanel>("pve.log")), e =>
            e.Text.Contains("Хранитель янтаря · Прерывание"));
        screen.Capture("pve-dungeon");
        var next = Open(home, width, height);
        next.Press("tab.Pve");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
        Assert.Equal("Подземелья · с группой", next.Find<ComboBox>("pve.mode").SelectedItem);
        next.Press("pve.edit");
        Assert.True(next.Find<CheckBox>("pve.field.accept").IsChecked);
    });
}
