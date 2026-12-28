using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Предпросмотр и управление учебным распылением в разделе профессий.</summary>
public sealed class SalvageScreenTests
{
    /// <summary>У ручной партии и новой добычи одинаковые фильтры. Повторный вход не запускает работу.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void BatchPreviewAndFreshExamplesShareFiltersAndNeverRestart(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("mode.Disenchant");
        Assert.False(screen.Find<Button>("pve.run").IsEnabled);
        screen.Choose("pve.salvage", (int)SalvageMode.Batch);
        Assert.True(screen.Find<CheckBox>("pve.item.1").IsChecked);
        Assert.False(screen.Find<CheckBox>("pve.item.3").IsEnabled);
        screen.Press("pve.item.1");
        Assert.Equal("1 / 6", screen.Find<TextBlock>("pve.selected").Text);
        Assert.Contains("Распылить", screen.Find<TextBlock>("pve.current").Text);
        if (width <= 670)
        {
            screen.Press("pve.toBags");
            var last = screen.Find<CheckBox>("pve.item.6");
            Assert.True(last.TranslatePoint(new Point(), screen).Y < height - 44);
        }
        screen.Capture("craft-bags");
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("1", screen.Find<TextBlock>("pve.salvaged").Text);
        Assert.Contains("×2", screen.Find<TextBlock>("pve.materials").Text);
        Assert.False(screen.Find<Button>("pve.run").IsEnabled);
        screen.Press("pve.review");
        screen.Choose("pve.salvage", (int)SalvageMode.Fresh);
        Assert.False(screen.Find<CheckBox>("pve.item.1").IsEnabled);
        Assert.True(screen.Find<CheckBox>("pve.item.2").IsChecked);
        screen.Choose("pve.example", (int)BagExample.Replaced);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Contains("сверка", screen.Find<TextBlock>("pve.current").Text);
        Assert.Equal("0", screen.Find<TextBlock>("pve.salvaged").Text);
        Assert.False(screen.Find<Button>("pve.run").IsEnabled);
        screen.Capture("pve-bag-conflict");
        screen.Press("pve.review");
        screen.Press("tab.Settings");
        screen.Find<TextBox>("pve.field.never").Text = "Лесной меч";
        Layout(screen);
        screen.Capture("pve-filters");
        screen.Press("pve.save");
        Assert.False(screen.Find<Button>("pve.run").IsEnabled);
        var next = Open(home, width, height);
        next.Press("mode.Disenchant");
        Assert.Equal((int)SalvageMode.Fresh, next.Find<ComboBox>("pve.salvage").SelectedIndex);
        Assert.False(next.Find<Button>("pve.run").IsEnabled);
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
    });
}
