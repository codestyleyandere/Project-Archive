using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Упражнение, серия и арена в настоящем дереве WPF на вымышленных данных.</summary>
public class PvpScreenTests
{
    /// <summary>Выбор игрока и получение урона независимы. При потере данных предупреждения снимаются.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void SelectionsAreSeparateFromDamageAndAlertsAreRemovedOnMissingData(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pvp");
        screen.Choose("pvp.mode", (int)PvpMode.Arena);
        screen.Choose("pvp.map", 1);
        screen.Choose("pvp.example", (int)MatchExample.LostState);
        screen.Press("pvp.auto");
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        screen.Press("pvp.step");
        Assert.Equal("Выбрали · 2", screen.Find<TextBlock>("pvp.ally.1.selected").Text);
        Assert.Equal("Урон · нет", screen.Find<TextBlock>("pvp.ally.1.damage").Text);
        Assert.Contains("Мира", screen.Find<TextBlock>("pvp.focusAlert").Text);
        screen.Choose("pvp.focus", 1);
        Assert.Equal("Выбрали · 3", screen.Find<TextBlock>("pvp.enemy.0.selected").Text);
        screen.Capture("pvp-focus");
        screen.Press("pvp.step");
        Assert.Equal("Выбрали · 1", screen.Find<TextBlock>("pvp.ally.1.selected").Text);
        Assert.Equal("Урон · есть", screen.Find<TextBlock>("pvp.ally.2.damage").Text);
        Assert.Equal(1, screen.Find<ComboBox>("pvp.focus").SelectedIndex);
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t) == "pvp.focusAlert");
        screen.Press("pvp.step");
        Assert.Contains("Нет данных", screen.Find<TextBlock>("pvp.noTargets").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t).EndsWith(".selected"));
        screen.Capture("pvp-focus-lost");
        screen.Press("pvp.refresh");
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        Assert.Equal(1, screen.Find<ComboBox>("pvp.focus").SelectedIndex);
        screen.Press("pvp.stop");
    });

    /// <summary>Помощник показывает решение выбранной ротации и очищает его после гибели.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void CoachShowsActualRotationForTheSampleAndLosesItOnDeath(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pvp");
        Assert.Equal(0, screen.Find<ComboBox>("pvp.mode").SelectedIndex);
        Assert.Equal(1, screen.Find<ComboBox>("pvp.rotation").SelectedIndex);
        screen.Capture("pvp-coach");
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        Assert.Contains("Мира", screen.Find<TextBlock>("pvp.task").Text);
        Assert.Contains("Обычная атака", screen.Find<TextBlock>("pvp.suggestion").Text);
        Assert.Equal(3, screen.Find<StackPanel>("pvp.allies").Children.OfType<Grid>().Count());
        screen.Press("pvp.fast");
        Assert.Contains("Лев", screen.Find<TextBlock>("pvp.task").Text);
        Assert.Contains("Прерывание", screen.Find<TextBlock>("pvp.suggestion").Text);
        screen.Capture("pvp-handoff");
        screen.Choose("pvp.route", (int)Approach.Defense);
        Assert.Contains("Охранять", screen.Find<TextBlock>("pvp.task").Text);
        screen.Choose("pvp.focus", 1);
        Assert.Contains("Обычная атака", screen.Find<TextBlock>("pvp.suggestion").Text);
        screen.Press("pvp.step");
        Assert.Contains("Защита", screen.Find<TextBlock>("pvp.suggestion").Text);
        screen.Press("tab.Modules");
        screen.Press("module.Simulator");
        screen.Press("tab.Simulator");
        screen.Press("pvp.run");
        Assert.Equal("На паузе", screen.Find<TextBlock>("pvp.state").Text);
        screen.Press("tab.Pvp");
        Assert.False(screen.Find<Button>("pvp.step").IsEnabled);
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        Assert.Contains("Контроль", screen.Find<TextBlock>("pvp.suggestion").Text);
        screen.Press("pvp.step");
        Assert.Contains("воскрешения", screen.Find<TextBlock>("pvp.task").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), t => AutomationProperties.GetAutomationId(t) == "pvp.suggestion");
        screen.Press("pvp.step");
        Assert.Equal(0, screen.Find<ComboBox>("pvp.focus").SelectedIndex);
        screen.Press("pvp.stop");
        Assert.False(screen.Find<Button>("pvp.stop").IsEnabled);
        screen.Choose("pvp.map", 1);
        screen.Choose("pvp.role", 2);
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        Assert.Contains("Мельница", screen.Find<TextBlock>("pvp.task").Text);
        Assert.Contains("Помощь союзнику", screen.Find<TextBlock>("pvp.suggestion").Text);
        screen.Capture("pvp-bases");
        screen.Press("pvp.stop");
        var again = Open(home, width, height);
        again.Press("tab.Pvp");
        Assert.Equal(1, again.Find<ComboBox>("pvp.map").SelectedIndex);
        Assert.Equal(2, again.Find<ComboBox>("pvp.role").SelectedIndex);
        Assert.Equal("Остановлено", again.Find<TextBlock>("pvp.state").Text);
    });

    /// <summary>В серии проверяем ручное приглашение, ограничение матчей и отдельный файл отчёта.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void SeriesHasManualInvitesSeparateReportsAndLimits(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pvp");
        screen.Choose("pvp.mode", (int)PvpMode.Series);
        screen.Choose("pvp.map", 2);
        screen.Choose("pvp.example", (int)MatchExample.Expiry);
        Assert.False(screen.Find<CheckBox>("pvp.auto").IsChecked);
        screen.Capture("pvp-series");
        screen.Press("pvp.run");
        screen.Press("pvp.fast");
        Assert.Contains("Просрочено · 1", screen.Find<TextBlock>("pvp.totals").Text);
        Assert.Equal("0 / 2", screen.Find<TextBlock>("pvp.progress").Text);
        Assert.False(screen.Find<Button>("pvp.step").IsEnabled);
        screen.Capture("pvp-invite");
        screen.Press("pvp.accept");
        screen.Press("pvp.fast");
        Assert.Contains("Три заставы", screen.Find<TextBlock>("pvp.field").Text);
        Assert.Equal("1 / 2", screen.Find<TextBlock>("pvp.progress").Text);
        screen.Press("pvp.accept");
        screen.Press("pvp.fast");
        Assert.Equal("180", screen.Find<TextBlock>("pvp.honor").Text);
        Assert.Equal("2 / 2", screen.Find<TextBlock>("pvp.progress").Text);
        Assert.Equal("1 / 2", screen.Find<TextBlock>("pvp.wins").Text);
        Assert.Equal("00:30", screen.Find<TextBlock>("pvp.queueTime").Text);
        Assert.Equal("02:40", screen.Find<TextBlock>("pvp.battleTime").Text);
        Assert.Contains("pvp-", screen.Find<TextBlock>("pvp.report").Text);
        screen.Capture("pvp-results");
        screen.Press("pvp.auto");
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        screen.Press("pvp.step");
        screen.Press("pvp.after");
        screen.Press("pvp.fast");
        Assert.Equal("1 / 2", screen.Find<TextBlock>("pvp.progress").Text);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(home, "Reports"), "pvp-*.json").Length);
        Assert.False(File.Exists(Path.Combine(home, "pve.json")));
    });

    /// <summary>Для арены видны обе команды. Потеря состояния требует ручного возобновления.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void ArenaCardIncludesBothTeamsAndStopsOnLostData(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pvp");
        screen.Choose("pvp.mode", (int)PvpMode.Arena);
        screen.Choose("pvp.map", 1);
        screen.Choose("pvp.example", (int)MatchExample.LostState);
        screen.Press("pvp.auto");
        screen.Press("pvp.run");
        screen.Press("pvp.step");
        screen.Press("pvp.step");
        screen.Press("pvp.step");
        Assert.Contains("3×3", screen.Find<TextBlock>("pvp.field").Text);
        Assert.Contains("Прерывание", screen.Find<TextBlock>("pvp.suggestion").Text);
        Assert.Contains(All<TextBlock>(screen.Find<StackPanel>("pvp.enemies")), t => t.Text.Contains("Лечение"));
        screen.Capture("pvp-arena");
        screen.Press("pvp.fast");
        Assert.False(screen.Find<Button>("pvp.run").IsEnabled);
        Assert.Equal("На паузе", screen.Find<TextBlock>("pvp.state").Text);
        screen.Press("pvp.refresh");
        Assert.Equal("На паузе", screen.Find<TextBlock>("pvp.state").Text);
        screen.Press("pvp.run");
        screen.Press("pvp.fast");
        Assert.Equal("—", screen.Find<TextBlock>("pvp.honor").Text);
        Assert.Equal("2 / 2", screen.Find<TextBlock>("pvp.progress").Text);
    });

    /// <summary>Две ожидающие заявки сменяются одним предложением в правильной фазе.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void DualQueueShowsTwoTicketsThenOneInvitation(int width, int height) => Run(home =>
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Pvp");
        screen.Choose("pvp.mode", (int)PvpMode.Series);
        screen.Choose("pvp.map", (int)BattleMap.Both);
        screen.Choose("pvp.limit", 0);
        screen.Press("pvp.run");
        Assert.Equal(2, screen.Find<StackPanel>("pvp.tickets").Children.Count);
        screen.Capture("pvp-dual-queue");
        screen.Press("pvp.step");
        Assert.Contains("Три заставы", screen.Find<TextBlock>("pvp.task").Text);
        Assert.Single(screen.Find<StackPanel>("pvp.tickets").Children.Cast<Grid>());
        screen.Press("pvp.accept");
        screen.Press("pvp.fast");
        Assert.Contains("Снято заявок · 1", screen.Find<TextBlock>("pvp.totals").Text);
        Assert.Equal("00:10", screen.Find<TextBlock>("pvp.queueTime").Text);
        Assert.Equal("1 / 1", screen.Find<TextBlock>("pvp.progress").Text);
        Assert.Equal((int)BattleMap.Both, screen.Find<ComboBox>("pvp.map").SelectedIndex);
    });

    /// <summary>Управление остаётся у активного матча и не начинает другой сеанс.</summary>
    [Fact]
    public void ActiveModeKeepsItsOwnControlsAndDoesNotRunOtherSessions() => Run(home =>
    {
        var screen = Open(home);
        screen.Press("tab.Pve");
        screen.Press("pve.run");
        screen.Press("tab.Pvp");
        screen.Press("session.return");
        screen.Press("tab.Pvp");
        screen.Press("pve.stop");
        screen.Press("pvp.run");
        screen.Press("tab.Pve");
        screen.Press("pvp.stop");
        Assert.True(screen.Find<Button>("pve.run").IsEnabled);
        Assert.Single(Directory.GetFiles(Path.Combine(home, "Reports"), "pvp-*.json"));
        Assert.Single(Directory.GetFiles(Path.Combine(home, "Reports"), "pve-*.json"));
    });

    /// <summary>Смена профиля завершает матч. Отсутствие нужной ротации объясняется в интерфейсе.</summary>
    [Fact]
    public void SwitchingProfileStopsAndMissingRotationIsExplained() => Run(home =>
    {
        var store = new RotationStore(home);
        var original = store.Load("Альдор");
        var second = original.Open("Искра", "Исцеление");
        store.Save(second with { Current = 0 });
        var screen = Open(home);
        screen.Press("tab.Pvp");
        screen.Press("pvp.run");
        screen.Press("tab.Rotations");
        screen.Choose("rotation.profile", 1);
        screen.Press("tab.Pvp");
        Assert.Equal("Остановлено", screen.Find<TextBlock>("pvp.state").Text);
        Assert.Single(Directory.GetFiles(Path.Combine(home, "Reports"), "pvp-*.json"));
        screen.Choose("pvp.profile", 0);
        var saved = store.Load("Альдор");
        var first = saved with { Current = 0 };
        store.Save(first.Update(first.Profile.Delete()));
        var next = Open(home);
        next.Press("tab.Pvp");
        Assert.False(next.Find<Button>("pvp.run").IsEnabled);
        Assert.Contains("отсутствует", next.Find<TextBlock>("pvp.missing").Text);
        next.Choose("pvp.rotation", 0);
        Assert.True(next.Find<Button>("pvp.run").IsEnabled);
    });
}
