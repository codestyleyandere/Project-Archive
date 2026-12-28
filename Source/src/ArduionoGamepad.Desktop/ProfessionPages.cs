using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Desktop;

/// <summary>Базовые профессии, их учебные показатели и журнал отдельных действий пользователя.</summary>
internal sealed partial class Dashboard
{
    /// <summary>Подписи примера для двух мест одной профессии. Числа взяты из утверждённого макета.</summary>
    private sealed record Sample(string Target1, string Target2, string Action,
        string Amount, string Quantity, string Attempts, string Count, string Last, string Other, string Value);

    /// <summary>Состояние кнопок на первом экране, отдельно от реальной работы таймеров тренировок.</summary>
    private enum DemoState { Running, Paused, Stopped }
    /// <summary>Состояние демо хранится в памяти окна для каждого персонажа и профессии.</summary>
    private sealed class ExampleSession
    {
        // Первый экран повторяет статичный пример №11. Фоновая задача при этом не создаётся.
        /// <summary>Состояние команд этого примера.</summary>
        public DemoState State { get; set; }
        /// <summary>Изменения выбора и команды, добавленные после открытия окна.</summary>
        public List<(string Time, string Message)> Events { get; } = [];
    }
    private static readonly Sample[] Examples =
    [
        new("Саронитовая жила", "Титановая жила", "Движение к жиле", "Добыто руды",
            "36 шт.", "Обработано жил", "14", "Получено 2 ед. руды", "Расстояние", "24 м"),
        new("Язык аспида", "Ледошип", "Движение к растению", "Собрано трав",
            "48 шт.", "Собрано растений", "21", "Собрано 3 ед. травы", "Расстояние", "16 м"),
        new("Фонтан Даларана", "Косяк борейского медузника", "Ожидание поклёвки",
            "Поймано рыбы", "26 шт.", "Забросов", "31", "Улов отправлен в сумку", "Наживка", "Яркая побрякушка")
    ];
    private readonly Dictionary<(string, Profession), ExampleSession> _sessions = [];
    // Восстанавливаем независимый журнал при возврате к тому же персонажу и занятию.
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
    // Состояние видимой карточки, включая паузу и остановку.
    private DemoState State => Session.State;
    // Данные экрана выбираются по базовой профессии.
    private Sample Example => Examples[(int)_job];
    // Подпись цели или места ловли зависит от выбранного примера.
    private string Target => Settings.Number == 1 ? Example.Target1 : Example.Target2;

    // Изменяем состояние только выбранной карточки и добавляем понятную запись.
    private void Command(DemoState state)
    {
        Session.State = state;
        Record(state switch
        {
            DemoState.Paused => "Пауза", DemoState.Stopped => "Сеанс остановлен", _ => Example.Action
        });
    }

    // Обновляем управление и журнал. При редактировании не пересоздаём открытые поля.
    private void Record(string text)
    {
        Session.Events.Add((DateTime.Now.ToString("HH:mm:ss"), text));
        _tools.Content = SessionTools();
        _status.Content = StatusBar();
        if (_section is Section.Overview or Section.Journal)
            DrawBody();
    }

    // Соединяем карточки персонажа и занятия с кратким журналом.
    private FrameworkElement Overview()
    {
        static FrameworkElement Stat(string name, string value, FrameworkElement? center = null)
        {
            var cell = Row((center == null ? 0 : -35, Txt(name, "#51647A")), (center == null ? 10 : -38, center ?? new Border()),
                (-27, Txt(value, strong: true).Id("stat." + name)));
            ((TextBlock)cell.Children[2]).TextAlignment = TextAlignment.Right;
            cell.Height = 36;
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
            : Row((-1, player), (14, new Border()), (-1, stats)), History(true).Space(top: 12));
        return content;
    }

    // Короткий обзор и полный журнал используют одни события, отличаясь объёмом показа.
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
        var more = preview ? Btn("Все события", () => Navigate(Section.Journal), style: "Flat", color: Blue,
            small: true).Id("journal.more") : null;
        if (more != null) more.Padding = new Thickness(4, 0, 4, 0);
        return PanelBox(Icon.Journal, "Журнал событий", view, more);
    }

    // Четыре флажка относятся только к выбранной профессии. Для рыбалки доступна отдельная проба.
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

    // Проигрываем готовый пример, сохраняем его отчёт и сообщаем результат в журнале.
    private void RunFishing()
    {
        var report = FishingTrial.Run(new FishingPlan(_character));
        string file = FishingReports.Save(_professionDirectory, report);
        Record($"Пробная рыбалка · {report.Casts} забросов · {report.Result.Collected} из {report.Result.Goal}");
        MessageBox.Show(Host, $"Забросы — {report.Casts}\nНужная рыба — {report.Result.Collected} из {report.Result.Goal}" +
            $"\n{report.Result.Session.Reason}\n\nОтчёт сохранён в {file}", "Пробная рыбалка · Демо",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // Короткие маршруты для первого запуска. Памятка по дизайну оставлена внизу.
    private FrameworkElement Guide()
    {
        Grid Link(string caption, string hint, Section section)
        {
            var button = Btn(caption, () => Navigate(section), Icon.Arrow, "Flat", Blue, true)
                .Id("guide." + section);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            return Row((155, button), (-1, Txt(hint, Ink, 13, wrap: true))).Space(6, 9, 14, 9);
        }

        var routes = Stack();
        foreach (var page in ModuleCatalog.Pages)
        {
            if (page.Section == Section.Style || !Available(page.Section)) continue;
            if (routes.Children.Count > 0) routes.Children.Add(Divider());
            routes.Children.Add(Link(page.Caption, page.Help, page.Section));
        }
        if (routes.Children.Count > 0) routes.Children.Add(Divider());
        routes.Children.Add(Link("Настройки", "Включите нужные разделы и режимы в настройках программы.", Section.Modules));
        var guide = Stack(
            Txt("Светлое окно Windows. Шрифт Segoe UI 14, подписи 13, журнал Consolas 13. Синий отмечает выбор и главное действие.", wrap: true),
            Txt("Снятие шкур и распыление находятся в «Профессиях». Для обработки после боя откройте параметры фарма в PvE.",
                wrap: true).Space(top: 8),
            Txt("Учебные данные и сведения клиента разделены. Команды демо не управляют игрой.", Muted, 13, wrap: true)
                .Space(top: 10));
        return Stack(PanelBox(Icon.Help, "С чего начать", routes),
            PanelBox(Icon.Journal, "Стандарт интерфейса · №11", guide.Space(14, 12, 14, 12)).Space(top: 14));
    }
}
