using Sirus.Core.Host;
using Sirus.Core.Logic;
using Sirus.Core.Model;

namespace Sirus.Desktop;

internal sealed partial class Dashboard
{
    private sealed record Sample(string Color, string Tint, string Target1, string Target2, string Action,
        string Amount, string Quantity, string Attempts, string Count, string Last, string Other, string Value);

    private enum DemoState { Running, Paused, Stopped }
    private sealed class ExampleSession
    {
        // Exactly like the reference, a static sample is visible until the user changes it.
        public DemoState State { get; set; }
        public List<(string Time, string Message)> Events { get; } = [];
    }
    private static readonly Sample[] Examples =
    [
        new("#97551e", "#faead8", "Саронитовая жила", "Титановая жила", "Движение к жиле", "Добыто руды",
            "36 шт.", "Обработано жил", "14", "Получено 2 ед. руды", "Расстояние", "24 м"),
        new("#26754a", "#dff2e5", "Язык аспида", "Ледошип", "Движение к растению", "Собрано трав",
            "48 шт.", "Собрано растений", "21", "Собрано 3 ед. травы", "Расстояние", "16 м"),
        new("#156695", "#dceefa", "Фонтан Даларана", "Косяк борейского медузника", "Ожидание поклёвки",
            "Поймано рыбы", "26 шт.", "Забросов", "31", "Улов отправлен в сумку", "Наживка", "Яркая побрякушка")
    ];
    private readonly Dictionary<(string, Profession), ExampleSession> _sessions = [];
    private ExampleSession Session
    {
        get
        {
            var id = (_character.Name, _job);
            if (!_sessions.TryGetValue(id, out var state))
                _sessions.Add(id, state = new ExampleSession());
            return state;
        }
    }
    private DemoState State => Session.State;
    private Sample Example => Examples[(int)_job];
    private string Target => Settings.Number == 1 ? Example.Target1 : Example.Target2;

    private void Command(DemoState state)
    {
        Session.State = state;
        Record(state switch
        {
            DemoState.Paused => "Пауза", DemoState.Stopped => "Сеанс остановлен", _ => Example.Action
        });
    }

    private void Record(string text)
    {
        Session.Events.Add((DateTime.Now.ToString("HH:mm:ss"), text));
        _tools.Content = SessionTools();
        _status.Content = StatusBar();
        if (_section is Section.Overview or Section.Journal)
            DrawBody();
    }

    private FrameworkElement Overview()
    {
        static FrameworkElement Stat(string name, string value, FrameworkElement? center = null)
        {
            var cell = Row((center == null ? 0 : -35, Txt(name, "#51647A")), (center == null ? 10 : -38, center ?? new Border()),
                (-27, Txt(value, strong: true).Id("stat." + name)));
            ((TextBlock)cell.Children[2]).TextAlignment = TextAlignment.Right;
            cell.Height = 37;
            return cell;
        }
        static StackPanel Rows(params FrameworkElement[] rows)
        {
            var content = Stack().Space(14, 0, 14);
            foreach (var row in rows)
            {
                if (content.Children.Count != 0)
                    content.Children.Add(Divider());
                content.Children.Add(row);
            }
            return content;
        }

        var bar = Frame(Row((-82, Frame(new Border(), "#279668", radius: 4)), (-18, new Border())), "#E5EBF2", radius: 4);
        bar.Height = 6;
        var player = PanelBox(Icon.Person, "Персонаж", Rows(
            Stat("Локация", Info.ProfileName(Settings.Number).Split(" · ")[0]),
            Stat("Здоровье", "82%", bar), Stat("Свободно в сумках", "18 из 80"), Stat("Время сеанса", "00:18:42")));
        var stats = PanelBox((Icon)_job, Info.Title, Rows(
            Stat(_job == Profession.Fishing ? "Место ловли" : "Цель", State == DemoState.Stopped ? "—" : Target),
            Stat(Example.Other, Example.Value), Stat(Example.Amount, Example.Quantity), Stat(Example.Attempts, Example.Count)));
        var content = Stack(_narrow ? Stack(player, stats.Space(top: 14))
            : Row((-1, player), (14, new Border()), (-1, stats)), History(true).Space(top: 14));
        return content;
    }

    private FrameworkElement History(bool preview)
    {
        List<(string Time, string Message)> items = [("18:41:58", Example.Last), ("18:42:09", Target), ("18:42:12", Example.Action)];
        items.AddRange(Session.Events);
        var log = Stack().Space(14, 10, 14, 10);
        for (int i = preview ? items.Count - 3 : 0; i < items.Count; i++)
        {
            bool last = i == items.Count - 1;
            var line = Row((75, Txt(items[i].Time, Muted, 13)),
                (-1, Txt(items[i].Message, last ? "#1562B4" : Ink, 13, last, true)));
            line.MinHeight = 23;
            TextBlock.SetFontFamily(line, new FontFamily("Consolas"));
            log.Children.Add(line);
        }
        log.Id("profession.log");
        var view = Scroll(log);
        view.MaxHeight = 200;
        view.ScrollChanged += (_, e) =>
        {
            if (e.ExtentHeightChange > 0)
                view.ScrollToEnd();
        };
        return PanelBox(Icon.Journal, "Журнал событий", view);
    }

    private FrameworkElement Options()
    {
        var c = Settings;
        string[] names = [Info.Option1, Info.Option2, Info.Option3, ProfessionInfo.Bags];
        bool[] values = [c.First, c.Second, c.Third, c.StopWhenFull];
        var options = Stack().Space(14, right: 14);
        for (int i = 0; i < names.Length; i++)
        {
            int option = i + 1;
            if (i > 0)
                options.Children.Add(Divider());
            var box = Check("", values[i], _ => Protect(() =>
                _character = _profiles.Change(_character.Name, _job, toggle: option))).Id("option." + option, names[i]);
            var label = new Label { Content = names[i], Target = box, Padding = new Thickness(0, 9, 0, 9),
                Foreground = Paint(Ink), Cursor = Cursors.Hand };
            label.MouseLeftButtonUp += (_, _) =>
            {
                box.IsChecked = !box.IsChecked;
                box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            options.Children.Add(Row((-1, label), (0, box)));
        }
        var panel = Stack(PanelBox((Icon)_job, Info.Title + " · Параметры", options));
        if (_job == Profession.Fishing)
        {
            var run = Btn("Пробная рыбалка", () => Protect(RunFishing), Icon.Play).Id("fishing.demo");
            panel.Children.Add(Row((0, run.Space(right: 12)), (-1, Txt("Пример с пятью забросами и отчётом на диске.",
                Muted, 13, wrap: true))).Space(top: 14));
        }
        return panel;
    }

    private void RunFishing()
    {
        var report = FishingTrial.Run(new FishingPlan(_character));
        string file = FishingReports.Save(_professionDirectory, report);
        Record($"Пробная рыбалка · {report.Casts} забросов · {report.Result.Collected} из {report.Result.Goal}");
        MessageBox.Show(Host, $"Забросы — {report.Casts}\nНужная рыба — {report.Result.Collected} из {report.Result.Goal}" +
            $"\n{report.Result.Session.Reason}\n\nОтчёт сохранён в {file}", "Пробная рыбалка · Демо",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static FrameworkElement Guide()
    {
        string[] guide =
        [
            "Основа — вариант №11. Светлое окно Windows шириной до 860 px. Фон #F5F7FA, белые панели, границы #D4DCE7, основной текст #203047.",
            "Шрифт Segoe UI, 14 px. Подписи 13 px, журнал Consolas 13 px. Отступы 10–18 px, скругления 5–6 px.",
            "Порядок элементов неизменен. Персонаж, профессия, профиль и управление, вкладки, рабочая область, строка состояния.",
            "Синий #1765BC обозначает выбор и основное действие. Охра, зелёный и голубой отличают профессии. Каждая пиктограмма сопровождается текстом.",
            "На вкладке обзора слева показываем персонажа, справа — показатели профессии, ниже — журнал с временем. Для рыбалки вместо расстояния показываем наживку.",
            "Пауза, продолжение и остановка доступны на каждой вкладке. Статус всегда указан словами."
        ];
        return PanelBox(Icon.Journal, "Стандарт интерфейса · №11",
            Stack(guide.Select(text => Txt(text, wrap: true).Space(18, 0, 18, 14)).ToArray()).Space(top: 16));
    }
}
