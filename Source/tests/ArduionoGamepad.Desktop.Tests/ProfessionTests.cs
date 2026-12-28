using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Основные занятия макета №11 на широком и узком экранах.</summary>
public class ProfessionTests
{
    /// <summary>Сверяем показатели, журнал, место и состояние каждого занятия после обхода соседних страниц.</summary>
    [Theory]
    [InlineData(860, 634)]
    [InlineData(640, 885)]
    public void EachJobKeepsDataAndSessionWhenVisitingOtherPages(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Capture("overview");
        Assert.Equal(0d, screen.Find<ScrollViewer>("body").ScrollableHeight);
        string[] targets = ["Титановая жила", "Ледошип", "Косяк борейского медузника"];
        foreach (var job in Enum.GetValues<Profession>())
        {
            screen.Press("mode." + job);
            screen.Choose("profession.profile", 1);
            screen.Press("tab.Settings");
            screen.Press("option.2");
            screen.Capture($"settings-{job}");
        }
        screen.Press("tab.Modules");
        screen.Press("module.Simulator");
        screen.Press("tab.Professions");
        foreach (var section in Enum.GetValues<Section>())
        {
            screen.Press("tab." + section);
            Assert.Equal(0d, screen.Find<ScrollViewer>("tabs").ScrollableWidth);
            foreach (var job in Enum.GetValues<Profession>())
            {
                if (section is not (Section.Overview or Section.Settings or Section.Journal))
                {
                    Assert.DoesNotContain(All<Button>(screen), b => AutomationProperties.GetAutomationId(b).StartsWith("mode."));
                    Assert.DoesNotContain(All<ComboBox>(screen), b => AutomationProperties.GetAutomationId(b) == "profession.profile");
                    screen.Press("tab.Professions");
                    screen.Press("mode." + job);
                    Assert.Equal(1, screen.Find<ComboBox>("profession.profile").SelectedIndex);
                    Assert.Equal("Работает", screen.Find<TextBlock>("profession.state").Text);
                    screen.Press("tab." + section);
                }
                else
                    screen.Press("mode." + job);
                if (section == Section.Pvp)
                {
                    Assert.Equal("Остановлено", screen.Find<TextBlock>("pvp.state").Text);
                    Assert.True(screen.Find<Button>("pvp.run").IsEnabled);
                    Assert.False(screen.Find<Button>("pvp.stop").IsEnabled);
                    continue;
                }
                if (section == Section.Pve)
                {
                    Assert.Equal("Остановлено", screen.Find<TextBlock>("pve.state").Text);
                    Assert.True(screen.Find<Button>("pve.run").IsEnabled);
                    Assert.False(screen.Find<Button>("pve.stop").IsEnabled);
                    continue;
                }
                if (section is Section.Rotations or Section.Simulator or Section.Style or Section.Client or Section.Modules)
                {
                    Assert.NotEmpty(screen.Find<TextBlock>("page.state").Text);
                    Assert.DoesNotContain(All<TextBlock>(screen), e => e.Text == "Движение к жиле");
                    continue;
                }
                Assert.Equal(1, screen.Find<ComboBox>("profession.profile").SelectedIndex);
                Assert.Equal("Работает", screen.Find<TextBlock>("profession.state").Text);
                if (section == Section.Overview)
                {
                    string key = job == Profession.Fishing ? "Место ловли" : "Цель";
                    Assert.Equal(targets[(int)job], screen.Find<TextBlock>("stat." + key).Text);
                    screen.Capture("overview-" + job);
                }
                if (section == Section.Settings)
                    Assert.True(screen.Find<CheckBox>("option.2").IsChecked);
                if (section == Section.Journal)
                    Assert.Contains(All<TextBlock>(screen.Find<StackPanel>("profession.log")),
                        e => e.Text.Contains(ProfessionInfo.For(job).Profile2));
                screen.Press("profession.run");
                Assert.Equal("На паузе", screen.Find<TextBlock>("profession.state").Text);
                screen.Press("profession.run");
                Assert.Equal("Работает", screen.Find<TextBlock>("profession.state").Text);
                screen.Press("profession.stop");
                Assert.False(screen.Find<Button>("profession.stop").IsEnabled);
                Assert.Equal("Остановлено", screen.Find<TextBlock>("profession.state").Text);
                screen.Press("profession.run");
                Assert.Contains(All<TextBlock>(screen), t => t.Text == "Демо");
                Assert.NotEmpty(screen.Find<TextBlock>("profession.action").Text);
            }
        }
        screen.Press("tab.Professions");
        screen.Press("tab.Journal");
        screen.Capture("journal");
        var reopened = Open(home, width, height);
        reopened.Press("tab.Settings");
        foreach (var job in Enum.GetValues<Profession>())
        {
            reopened.Press("mode." + job);
            Assert.True(reopened.Find<CheckBox>("option.2").IsChecked);
            Assert.Equal(1, reopened.Find<ComboBox>("profession.profile").SelectedIndex);
        }
    });
}
