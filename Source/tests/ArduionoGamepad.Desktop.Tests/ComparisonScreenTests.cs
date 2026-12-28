namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Проверка двух версий ротации через форму, библиотеку шагов и повторное открытие.</summary>
public class ComparisonScreenTests
{
    /// <summary>Путь от закрепления А до отмены последнего изменения не должен переключить активный профиль.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    [InlineData(600, 730)]
    public void FreezeEditCompareReopenAndUndoWithoutChangingActiveProfile(int width, int height) => Run(home =>
    {
        var screen = OpenWithSimulator(home, width, height);
        screen.Press("tab.Simulator");
        screen.Press("sample.compare");
        Assert.False(Directory.Exists(home) && File.Exists(Path.Combine(home, "comparisons.json")));
        Assert.Equal("Защита", screen.Find<TextBlock>("compare.a.action").Text);
        screen.Press("compare.pin");
        screen.Press("compare.add");
        Assert.Equal(1, screen.Find<ComboBox>("compare.step").SelectedIndex);
        screen.Press("compare.back");
        screen.Find<TextBox>("sample.PlayerHealth").Text = "63";
        screen.Press("available.Прерывание");
        screen.Press("sample.compare");
        Assert.Contains("63%", screen.Find<TextBlock>("compare.state").Text);
        Assert.Contains("Недоступны", screen.Find<TextBlock>("compare.ready").Text);
        screen.Press("compare.add");
        screen.Press("tab.Rotations");
        screen.Press("up.1");
        screen.Press("rotation.check");
        screen.Press("sample.compare");
        Assert.Equal("Отличий · 1/2", screen.Find<TextBlock>("compare.differences").Text);
        screen.Press("compare.go.0");
        Assert.Equal("Защита", screen.Find<TextBlock>("compare.a.action").Text);
        Assert.Equal("Прерывание", screen.Find<TextBlock>("compare.b.action").Text);
        Assert.Contains("выше выбрано", screen.Find<TextBlock>("compare.reason").Text);
        Assert.Equal(0, screen.Find<ScrollViewer>("body").ScrollableWidth);
        Assert.True(screen.Find<Button>("compare.pin").ActualWidth > 70);
        screen.Capture("rotation-comparison");
        screen.Press("compare.a.details");
        Assert.Contains("Прерывание", screen.Find<TextBlock>("compare.a.details.text").Text);
        screen.Press("compare.fields");
        Assert.Contains("Обычная атака", screen.Find<TextBlock>("compare.fields.text").Text);
        var next = Open(home, width, height);
        next.Press("tab.Simulator");
        next.Press("sample.compare");
        Assert.Equal("Отличий · 1/2", next.Find<TextBlock>("compare.differences").Text);
        next.Choose("compare.step", 2);
        Assert.Contains("63%", next.Find<TextBlock>("compare.state").Text);
        next.Press("compare.remove");
        Assert.Equal("Сохранено · 1/16", next.Find<TextBlock>("compare.count").Text);
        next.Press("compare.undo");
        Assert.Equal("Сохранено · 2/16", next.Find<TextBlock>("compare.count").Text);
        next.Press("compare.open");
        Assert.Equal("63", next.Find<TextBox>("sample.PlayerHealth").Text);
        Assert.False(next.Find<CheckBox>("available.Прерывание").IsChecked);
        Assert.Equal("Обычная атака", next.Find<TextBlock>("sample.next").Text);
        Assert.Single(new RotationStore(home).Load("Альдор").Profile.Rotations);
    });

    /// <summary>Ошибочное значение и повреждённый набор не подменяют данные ручного симулятора.</summary>
    [Fact]
    public void MalformedValuesAndDamagedSetCannotReplaceOrBlockManualData() => Run(home =>
    {
        var screen = OpenWithSimulator(home);
        screen.Press("tab.Simulator");
        var number = screen.Find<TextBox>("sample.Primary");
        number.Text = "110";
        Assert.False(screen.Find<Button>("sample.compare").IsEnabled);
        number.Text = "66";
        Directory.CreateDirectory(home);
        var path = Path.Combine(home, "comparisons.json");
        File.WriteAllText(path, "{");
        screen.Press("sample.compare");
        Assert.Contains("comparisons.json", screen.Find<TextBlock>("compare.error").Text);
        screen.Press("compare.back");
        Assert.Equal("66", screen.Find<TextBox>("sample.Primary").Text);
        Assert.Equal("{", File.ReadAllText(path));
    });

    /// <summary>Выбор разных ротаций и копии для сравнения не влияет на текущую специализацию.</summary>
    [Fact]
    public void TwoDifferentRotationsAndSnapshotNeverChangeTheProfileSelection() => Run(home =>
    {
        var rotations = new RotationStore(home);
        var lib = rotations.Load("Альдор");
        var copy = Rotation.Example with { Name = "Второй вариант" };
        rotations.Save(lib.Update(lib.Profile.Add(copy.Move(1, 0))));
        var screen = OpenWithSimulator(home);
        screen.Press("tab.Simulator");
        screen.Press("sample.compare");
        Assert.Equal(1, screen.Find<ComboBox>("compare.left").SelectedIndex);
        Assert.Equal(0, screen.Find<ComboBox>("compare.right").SelectedIndex);
        screen.Press("compare.pin");
        screen.Choose("compare.left", 0);
        screen.Choose("compare.right", 1);
        Assert.Equal("Защита", screen.Find<TextBlock>("compare.a.action").Text);
        Assert.Equal("Прерывание", screen.Find<TextBlock>("compare.b.action").Text);
        screen.Press("compare.back");
        Assert.Equal(1, screen.Find<ComboBox>("sample.rotation").SelectedIndex);
        Assert.Equal(1, rotations.Load("Альдор").Profile.Selected);
    });

    /// <summary>При внешней правке сохраняем выбор и предлагаем явное перечитывание.</summary>
    [Fact]
    public void ExternalChangeKeepsTheCurrentSelectionAndAllowsAnExplicitReload() => Run(home =>
    {
        var screen = OpenWithSimulator(home);
        screen.Press("tab.Simulator");
        screen.Press("sample.compare");
        var other = new ComparisonStore(home);
        var set = other.Load("Альдор", "Воздаяние");
        other.Save("Альдор", "Воздаяние", set.Append(new() { Health = 7 }));
        screen.Press("compare.add");
        Assert.Contains("другом окне", screen.Find<TextBlock>("compare.error").Text);
        Assert.Equal(0, screen.Find<ComboBox>("compare.step").SelectedIndex);
        screen.Press("compare.reload");
        screen.Choose("compare.step", 1);
        Assert.Contains("7%", screen.Find<TextBlock>("compare.state").Text);
    });
}
