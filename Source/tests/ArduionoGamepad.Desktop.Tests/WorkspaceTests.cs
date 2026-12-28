using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Diagnostics;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Проверки расположения разделов и состояния страниц при переходах.</summary>
public class WorkspaceTests
{
    /// <summary>После остановки с соседней вкладки восстанавливается отступ и сохраняется открытая ручная форма.</summary>
    [Theory]
    [InlineData("Pve", "pve", 860, 16)]
    [InlineData("Pvp", "pvp", 640, 10)]
    public void StoppingOnAnotherTabRestoresSpacingWithoutRecreatingTheManualForm(
        string tab, string prefix, int width, int gap) => Run(home =>
    {
        var root = OpenWithSimulator(home, width, 850);
        root.Press("tab." + tab);
        root.Press(prefix + ".run");
        root.Press("tab.Simulator");
        var input = root.Find<TextBox>("sample.Primary");
        input.Text = "101";
        Layout(root);
        var content = Assert.IsAssignableFrom<FrameworkElement>(root.Find<ScrollViewer>("body").Content);
        Assert.Equal(0, content.Margin.Top);
        root.Press(prefix + ".stop");
        Assert.Equal(gap, content.Margin.Top);
        Assert.Same(input, root.Find<TextBox>("sample.Primary"));
        Assert.Equal("101", input.Text);
        Assert.False(root.Find<Button>("sample.compare").IsEnabled);
    });

    private const string Snapshot = "AGP1~1798378932~5.4.8.18414~Ясень~Паладин~Воздаяние~39~Нефритовый лес~820~1000~MANA~65~100";

    /// <summary>Личный снимок отображается по явной команде и не добавляется в библиотеку ротаций.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void ClientSnapshotIsManualPrivateAndSeparateFromTheLibrary(int width, int height) => Run(home =>
    {
        var log = new ClientObserver(new ClientSettingsStore(home), detect: () => WindowPresence.Visible);
        var root = new Dashboard(home, new RotationStore(home), client: log);
        Layout(root, width, height);
        root.Press("tab.Client");
        root.Press("client.watch");
        root.Press("client.character");
        root.Capture("client-character-empty");
        Assert.False(root.Find<Button>("snapshot.show").IsEnabled);
        root.Press("snapshot.example");
        Assert.Equal("Демо · пример", root.Find<TextBlock>("snapshot.source").Text);
        root.Capture("client-character");
        var line = root.Find<TextBox>("snapshot.input");
        line.Text = Snapshot;
        root.Press("snapshot.show");
        Assert.Equal("Вставленная строка", root.Find<TextBlock>("snapshot.source").Text);
        Assert.Contains("Ясень", root.Find<TextBlock>("snapshot.name").Text);
        Assert.Contains("820 из 1000", root.Find<TextBlock>("snapshot.health").Text);
        Assert.Contains("65 из 100", root.Find<TextBlock>("snapshot.power").Text);
        line.Text = "AGP1~bad";
        root.Press("snapshot.show");
        Assert.NotEmpty(root.Find<TextBlock>("snapshot.error").Text);
        Assert.DoesNotContain(All<TextBlock>(root), t => t.Text.Contains("Ясень"));
        Directory.CreateDirectory(home);
        string file = Path.Combine(home, CharacterSnapshot.AddOnFile);
        File.WriteAllText(file, $"ArduionoGamepadSnapshot = \"{Snapshot}\"");
        Assert.Single(All<SnapshotPanel>(root)).OpenFile(file);
        Layout(root);
        Assert.Equal("Выбранный файл", root.Find<TextBlock>("snapshot.source").Text);
        root.Press("snapshot.clear");
        Assert.Empty(line.Text);
        Assert.False(line.CanUndo);
        line.Text = Snapshot;
        root.Press("snapshot.show");
        root.Press("client.logs");
        Assert.Empty(line.Text);
        Assert.False(line.CanUndo);
        Assert.Equal(Visibility.Visible, root.Find<Button>("client.watch").Visibility);
        root.Press("client.character");
        line.Text = Snapshot;
        root.Press("snapshot.show");
        root.Press("tab.Rotations");
        Assert.Empty(line.Text);
        Assert.False(line.CanUndo);
        Assert.DoesNotContain(All<TextBlock>(root), t => t.Text.Contains("Ясень"));
        root.Press("tab.Client");
        Assert.False(root.Find<Button>("snapshot.show").IsEnabled);
        Assert.DoesNotContain(All<TextBlock>(root), t => t.Text.Contains("Ясень"));
        foreach (var path in Directory.EnumerateFiles(home, "*.json", SearchOption.AllDirectories))
            Assert.DoesNotContain("Ясень", File.ReadAllText(path));
    });

    /// <summary>Все доступные разделы помещаются в строке. Возврат открывает прежнюю профессию и её страницу.</summary>
    [Theory]
    [InlineData(600)]
    [InlineData(640)]
    [InlineData(671)]
    [InlineData(790)]
    [InlineData(860)]
    public void NavigationStaysReachableAndRestoresTheLastProfessionPage(int width) => Run(home =>
    {
        var root = OpenWithSimulator(home, width, 750);
        var navigation = root.Find<ScrollViewer>("tabs");
        Assert.Equal(0, navigation.ScrollableWidth);
        var tabs = All<Button>(navigation).ToArray();
        Assert.Equal(7, tabs.Length);
        double previous = 0;
        foreach (var tab in tabs)
        {
            double left = tab.TranslatePoint(new Point(0, 0), navigation).X;
            Assert.True(tab.ActualWidth > 30 && left >= previous);
            previous = left + tab.ActualWidth;
            Assert.True(previous <= navigation.ActualWidth);
        }
        root.Press("mode.Herbalism");
        root.Press("journal.more");
        Assert.NotEmpty(All<TextBlock>(root.Find<StackPanel>("profession.log")));
        root.Press("tab.Settings");
        root.Press("tab.Style");
        if (width is 860 or 640) root.Capture("guide");
        root.Press("guide.Simulator");
        root.Press("tab.Professions");
        Assert.Contains(All<TextBlock>(root), b => b.Text == "Травничество · Параметры");
        Assert.True(root.Find<CheckBox>("option.1").IsEnabled);
        root.Press("tab.Overview");
        Assert.Equal("Язык аспида", root.Find<TextBlock>("stat.Цель").Text);
    });
}
