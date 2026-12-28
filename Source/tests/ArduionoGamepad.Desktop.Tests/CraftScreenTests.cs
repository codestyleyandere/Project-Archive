using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Шесть карточек профессий, сохранение прежних профилей и один активный сеанс.</summary>
public sealed class CraftScreenTests
{
    /// <summary>На опорных ширинах проверяем шесть карточек и отсутствие перенесённых профессий в боевом списке.</summary>
    [Theory]
    [InlineData(600)]
    [InlineData(640)]
    [InlineData(671)]
    [InlineData(790)]
    [InlineData(860)]
    public void SixCardsFitAndCombatListContainsOnlyCombatActivities(int width) => Run(home =>
    {
        var screen = Open(home, width, 885);
        foreach (var id in new[] { "Mining", "Herbalism", "Fishing", "Skin", "ClothRoute", "Disenchant" })
        {
            screen.Press("mode." + id);
            var cards = All<Button>(screen).Where(b => AutomationProperties.GetAutomationId(b).StartsWith("mode.")).ToArray();
            Assert.Equal(6, cards.Length);
            foreach (var card in cards)
            {
                var name = Assert.Single(All<TextBlock>(card));
                var measure = new TextBlock { FontFamily = name.FontFamily, FontSize = name.FontSize,
                    FontWeight = name.FontWeight, Text = name.Text, TextWrapping = TextWrapping.Wrap };
                TextOptions.SetTextFormattingMode(measure, TextFormattingMode.Display);
                measure.Measure(new Size(name.ActualWidth, double.PositiveInfinity));
                Assert.True(measure.DesiredSize.Height <= name.ActualHeight + 1,
                    $"{width} · {name.Text} · нужно {measure.DesiredSize.Height}, доступно {name.ActualHeight}");
                Assert.InRange(name.TranslatePoint(new Point(0, name.ActualHeight), card).Y, 0, card.ActualHeight);
                if (id == "ClothRoute" && width == 600)
                    screen.Capture("six-jobs");
                Assert.InRange(card.TranslatePoint(new Point(card.ActualWidth, 0), screen).X, 0, width);
            }
            Assert.Equal("Выбрано", AutomationProperties.GetItemStatus(screen.Find<Button>("mode." + id)));
        }
        screen.Press("tab.Pve");
        var modes = screen.Find<ComboBox>("pve.mode").Items.Cast<string>().ToArray();
        Assert.DoesNotContain(modes, label => label.Contains("Распыл") || label.Contains("шкур"));
        Assert.Contains("Фарм выбранных мобов", modes);
        Assert.False(File.Exists(Path.Combine(home, "pve.json")));
    });

    /// <summary>Старая запись с профессией открывается без автоматической перезаписи документа.</summary>
    [Theory]
    [InlineData(PveMode.Skin)]
    [InlineData(PveMode.Disenchant)]
    public void OldModeOpensInProfessionsWithoutTouchingTheFile(PveMode oldMode) => Run(home =>
    {
        var store = new PveStore(home);
        var profile = new PveProfile("Альдор", "Воздаяние", "Одна цель")
        {
            Mode = oldMode, Hunt = new() { SkinGoal = 12 }, Salvage = new() { Mode = SalvageMode.Batch }
        };
        store.Save(profile);
        string saved = File.ReadAllText(store.FilePath);
        var screen = Open(home);
        screen.Press("tab.Pve");
        Assert.Equal("Фарм выбранных мобов", screen.Find<ComboBox>("pve.mode").SelectedItem);
        screen.Press("tab.Professions");
        screen.Press("mode.Skin");
        screen.Press("tab.Settings");
        Assert.Equal("12", screen.Find<TextBox>("pve.field.skinGoal").Text);
        screen.Press("pve.cancel");
        screen.Press("mode.Disenchant");
        Assert.Equal("Разобрать сумки", screen.Find<ComboBox>("pve.salvage").SelectedItem);
        Assert.Equal(saved, File.ReadAllText(store.FilePath));
    });

    /// <summary>При обычном переходе партия не теряет отметки, при изменении общих условий требуется новая сверка.</summary>
    [Fact]
    public void BatchSurvivesNavigationAndRefreshesAfterChangingSharedParameters() => Run(home =>
    {
        var screen = Open(home);
        screen.Press("mode.Disenchant");
        screen.Choose("pve.salvage", (int)SalvageMode.Batch);
        screen.Press("pve.item.1");
        screen.Press("tab.Pve");
        screen.Press("tab.Professions");
        Assert.False(screen.Find<CheckBox>("pve.item.1").IsChecked);
        screen.Press("tab.Pve");
        screen.Press("pve.edit");
        screen.Find<TextBox>("pve.field.reserve").Text = "5";
        screen.Press("pve.save");
        screen.Press("tab.Professions");
        Assert.True(screen.Find<CheckBox>("pve.item.1").IsChecked);
        screen.Press("pve.run");
        screen.Press("pve.fast");
        Assert.Equal("2", screen.Find<TextBlock>("pve.salvaged").Text);
    });

    /// <summary>Редактор и остановка с соседней страницы остаются привязаны к исходному занятию.</summary>
    [Fact]
    public void EditingAndStoppingFromOtherPagesKeepsTheOriginalOwner() => Run(home =>
    {
        var screen = Open(home, 860, 860);
        screen.Press("tab.Pve");
        screen.ChooseCombat(PveMode.Quest);
        screen.Press("tab.Professions");
        screen.Press("mode.Skin");
        screen.Press("tab.Settings");
        screen.Find<TextBox>("pve.field.skinGoal").Text = "16";
        screen.Press("tab.Pve");
        screen.Press("session.return");
        Assert.Equal("16", screen.Find<TextBox>("pve.field.skinGoal").Text);
        screen.Press("pve.save");
        screen.Press("pve.run");
        screen.Press("pve.step");
        screen.Press("tab.Journal");
        Assert.NotEmpty(All<TextBlock>(screen.Find<StackPanel>("pve.log")));
        screen.Press("mode.Disenchant");
        screen.Press("session.return");
        screen.Press("pve.run");
        Assert.Equal("На паузе", screen.Find<TextBlock>("pve.state").Text);
        screen.Press("tab.Pvp");
        screen.Press("session.return");
        Assert.Equal("Выбрано", AutomationProperties.GetItemStatus(screen.Find<Button>("mode.Skin")));
        screen.Press("tab.Pve");
        screen.Press("pve.stop");
        Assert.Equal("Прокачка на квестах", screen.Find<ComboBox>("pve.mode").SelectedItem);
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t) == "pve.report");
        var report = Assert.Single(Directory.GetFiles(Path.Combine(home, "Reports")));
        Assert.Contains("\"mode\": \"Skin\"", File.ReadAllText(report));
        screen.Press("tab.Professions");
        Assert.NotEmpty(screen.Find<TextBlock>("pve.report").Text);
        var next = Open(home);
        next.Press("tab.Pve");
        Assert.Equal("Прокачка на квестах", next.Find<ComboBox>("pve.mode").SelectedItem);
        next.Press("tab.Professions");
        next.Press("mode.Skin");
        Assert.Equal("Остановлено", next.Find<TextBlock>("pve.state").Text);
    });
}
