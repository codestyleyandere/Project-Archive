using System.Windows.Threading;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Состояние диагностической страницы на временной папке с контрольными строками.</summary>
public class ClientScreenTests
{
    private const string Login = "12/27 18:42:12.001  LOGIN: COP_LOGIN_CHARACTER Альдор-скрыт 10.0.0.1\n";

    /// <summary>Наблюдение работает независимо от учебной задачи и не возобновляется при обычном возврате.</summary>
    [Theory]
    [InlineData(860, 860)]
    [InlineData(640, 885)]
    public void ObservationsAreIndependentOfDemoAndDoNotRestart(int width, int height) => Run(home =>
    {
        var game = Path.Combine(home, "Игра");
        string logs = Path.Combine(game, "Logs");
        Directory.CreateDirectory(logs);
        string file = Path.Combine(logs, "connection.log");
        File.WriteAllText(file, "12/27 18:41:57.121  COP_CONNECT\n12/27 18:41:58.658  COP_AUTHENTICATE\n" +
            "12/27 18:42:09.725  COP_GET_CHARACTERS\n" + Login);
        var presence = WindowPresence.Visible;
        int checks = 0;
        var settings = new ClientSettingsStore(home);
        var source = new ClientObserver(settings, () => game, () => { checks++; return presence; },
            dir => new(dir, "WoW.exe", "5.4.8.18414"));
        var screen = new Dashboard(home, new RotationStore(home), client: source);
        Layout(screen, width, height);
        screen.Press("tab.Client");
        Assert.Equal(0, checks);
        Assert.False(File.Exists(settings.FilePath));
        Assert.Equal("Ожидает проверки", screen.Find<TextBlock>("client.activity").Text);
        Assert.Equal("Нет данных", screen.Find<TextBlock>("client.window").Text);
        Assert.Equal("Только просмотр", screen.Find<TextBlock>("page.state").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), e => e.Text == "Профиль демо");
        screen.Press("client.check");
        Assert.Equal(1, checks);
        Assert.StartsWith("5.4.8.18414", screen.Find<TextBlock>("client.version").Text);
        Assert.Equal("Окно открыто", screen.Find<TextBlock>("client.window").Text);
        Assert.Contains("История · 4", screen.Find<TextBlock>("client.counts").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), e => e.Text.Contains("Альдор-скрыт") || e.Text.Contains("10.0.0.1"));
        presence = WindowPresence.Minimized;
        screen.Press("client.watch");
        Assert.Equal("Окно свёрнуто", screen.Find<TextBlock>("client.window").Text);
        Assert.Equal(Visibility.Visible, screen.Find<Button>("client.stop").Visibility);
        File.AppendAllText(file, "12/27 18:42:19.012  LOGIN: LOGIN_STATE_DISCONNECTED\n");
        screen.Press("client.check");
        Assert.Contains("Новые · 1", screen.Find<TextBlock>("client.counts").Text);
        screen.Capture("client-test");
        Assert.StartsWith("Наблюдение", screen.Find<TextBlock>("client.activity").Text);
        Assert.DoesNotContain(All<Button>(screen), b => AutomationProperties.GetAutomationId(b) == "profession.stop");
        presence = WindowPresence.Missing;
        screen.Press("client.check");
        Assert.Equal("Окно не найдено", screen.Find<TextBlock>("client.window").Text);
        Assert.Contains("Новые · 1", screen.Find<TextBlock>("client.counts").Text);
        screen.Press("tab.Professions");
        screen.Press("mode.Fishing");
        screen.Press("profession.stop");
        Assert.Equal("Остановлено", screen.Find<TextBlock>("profession.state").Text);
        screen.Press("tab.Settings");
        screen.Press("tab.Client");
        Assert.Equal(Visibility.Visible, screen.Find<Button>("client.watch").Visibility);
        Assert.StartsWith("Проверено в", screen.Find<TextBlock>("client.activity").Text);
        screen.Choose("client.kind", 1);
        Assert.Contains("файл отсутствует", screen.Find<TextBlock>("client.file").Text);
        Assert.Empty(screen.Find<TextBlock>("client.counts").Text);
        Assert.DoesNotContain(All<TextBlock>(screen), e => e.Text.Contains("входе персонажа"));
        Assert.False(File.Exists(Path.Combine(logs, "WoWCombatLog.txt")));
        screen.Capture("client-test-missing");
        var reopened = Open(home, width, height);
        reopened.Press("tab.Client");
        Assert.Equal(game, reopened.Find<TextBlock>("client.folder").Text);
        Assert.Equal(1, reopened.Find<ComboBox>("client.kind").SelectedIndex);
        Assert.Equal("Ожидает проверки", reopened.Find<TextBlock>("client.activity").Text);
        Assert.False(Directory.Exists(Path.Combine(home, "Reports")));
    });

    /// <summary>После смены папки нет чужих событий. Повреждение настроек не закрывает другие разделы.</summary>
    [Fact]
    public void FolderChangeClearsPreviousEventsAndBadSettingsDoNotBreakOtherTabs() => Run(home =>
    {
        Directory.CreateDirectory(home);
        var store = new ClientSettingsStore(home);
        File.WriteAllText(store.FilePath, "broken");
        var source = new ClientObserver(store, detect: () => WindowPresence.Visible);
        var screen = new Dashboard(home, new RotationStore(home), client: source);
        Layout(screen, 640, 885);
        screen.Press("tab.Client");
        Assert.Equal(Visibility.Visible, screen.Find<TextBlock>("client.warning").Visibility);
        screen.Press("client.check");
        Assert.Equal("Окно открыто", screen.Find<TextBlock>("client.window").Text);
        Assert.Equal("Выберите папку игры", screen.Find<TextBlock>("client.version").Text);
        var first = Path.Combine(home, "first");
        string logs = Path.Combine(first, "Logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "connection.log"), Login);
        var panel = screen.Find<ClientPanel>("client.panel");
        panel.ChangeSource(first, ClientLogKind.Connection);
        Layout(screen);
        Assert.Contains("История · 1", screen.Find<TextBlock>("client.counts").Text);
        Assert.Equal("Файл WoW не найден", screen.Find<TextBlock>("client.version").Text);
        screen.Press("client.watch");
        panel.ChangeSource(Path.Combine(home, "second"), ClientLogKind.Connection);
        Layout(screen);
        Assert.Empty(screen.Find<TextBlock>("client.counts").Text);
        Assert.Equal(Visibility.Visible, screen.Find<Button>("client.watch").Visibility);
        Assert.Contains("файл отсутствует", screen.Find<TextBlock>("client.file").Text);
        Assert.Equal("broken", File.ReadAllText(store.FilePath));
        screen.Press("tab.Pve");
        screen.Press("pve.run");
        screen.Press("tab.Client");
        screen.Press("client.check");
        Assert.True(screen.Find<Button>("pve.stop").IsEnabled);
        screen.Press("pve.stop");
        Assert.Equal("Только просмотр", screen.Find<TextBlock>("page.state").Text);
        Assert.Equal("Окно открыто", screen.Find<TextBlock>("client.window").Text);
        screen.Press("tab.Professions");
        Assert.Equal("Работает", screen.Find<TextBlock>("profession.state").Text);
    });

    /// <summary>Ошибочная конфигурация не блокирует приложение, несовпадение версии видно на экране.</summary>
    [Fact]
    public void InvalidClientProfileLeavesOtherTabsAvailableAndVersionDifferencesAreVisible() => Run(home =>
    {
        Directory.CreateDirectory(home);
        string config = Path.Combine(home, "client-profile.jsonc");
        File.WriteAllText(config, "{}");
        var fallback = ClientObserver.Create(home, home, null);
        var screen = new Dashboard(home, new RotationStore(home), client: fallback);
        Layout(screen, 640, 885);
        screen.Press("tab.Client");
        Assert.Contains("встроенный профиль", screen.Find<TextBlock>("client.warning").Text);
        screen.Press("tab.Rotations");
        Assert.Equal("{}", File.ReadAllText(config));

        var other = new ClientObserver(new ClientSettingsStore(home), () => home, () => WindowPresence.Missing,
            dir => new(dir, "WoW.exe", "3.3.5.12340"));
        screen = new Dashboard(home, new RotationStore(home), client: other);
        Layout(screen, 640, 885);
        screen.Press("tab.Client");
        screen.Press("client.check");
        Assert.Contains("5.4.8.18414", screen.Find<TextBlock>("client.warning").Text);
        Assert.Contains("3.3.5.12340", screen.Find<TextBlock>("client.version").Text);
        Assert.Equal("{}", File.ReadAllText(config));
    });

    /// <summary>Таймер замечает дописанную строку и прекращает чтение при выгрузке экрана.</summary>
    [Fact]
    public void TimerReadsAnAppendAndStopsWhenDashboardUnloads() => Run(home =>
    {
        var logs = Path.Combine(home, "Logs");
        Directory.CreateDirectory(logs);
        var path = Path.Combine(logs, "connection.log");
        File.WriteAllText(path, "");
        var frame = new DispatcherFrame();
        var calls = 0;
        var source = new ClientObserver(new ClientSettingsStore(home), () => home, () =>
        {
            if (++calls == 2) frame.Continue = false;
            return WindowPresence.Missing;
        });
        var screen = new Dashboard(home, new RotationStore(home), client: source);
        Layout(screen, 860, 860);
        screen.Press("tab.Client");
        screen.Press("client.watch");
        File.AppendAllText(path, Login);
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timeout.Tick += (_, _) => frame.Continue = false;
        timeout.Start();
        Dispatcher.PushFrame(frame);
        timeout.Stop();
        Layout(screen);
        Assert.Equal(2, calls);
        Assert.Contains("Новые · 1", screen.Find<TextBlock>("client.counts").Text);
        screen.Press("client.stop");
        Assert.Equal(Visibility.Visible, screen.Find<Button>("client.watch").Visibility);
        screen.Press("client.watch");
        screen.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        Assert.Equal(Visibility.Collapsed, screen.Find<Button>("client.stop").Visibility);
        Assert.Equal(Login, File.ReadAllText(path));
    });
}
