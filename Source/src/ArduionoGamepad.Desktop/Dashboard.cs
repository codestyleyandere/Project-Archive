using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>
/// Внешние разделы и три локальные вкладки профессий. Порядок первых трёх значений используется
/// переключателем.
/// </summary>
internal enum Section { Overview, Settings, Journal, Rotations, Simulator, Pve, Pvp, Client, Style, Modules }

/// <summary>Каркас главного окна. Содержание каждого раздела находится в своём файле *Page.cs.</summary>
internal sealed partial class Dashboard : Border
{
    private readonly ProfileStore _profiles;
    private readonly string _professionDirectory;
    private readonly RotationStore _rotations;
    private readonly ClientObserver _client;
    private ClientWorkspace? _clientPanel;
    private CharacterProfiles _character;
    private Library _library;
    private readonly Grid _grid = new();
    private readonly ScrollViewer _body = Scroll(new Border());
    private readonly ContentControl _title = new(), _modes = new(), _tools = new(), _tabs = new(), _status = new();
    private Profession _job;
    private Section _section;
    private bool _narrow, _shortTabs, _compactModes;
    // Окно нужно только для его собственных команд и системных диалогов.
    private Window Host => Window.GetWindow(this);
    // Номер места и флажки выбранного базового занятия.
    private ProfileChoice Settings => _character.Get(_job);
    // Подписи и названия мест того же занятия.
    private ProfessionInfo Info => ProfessionInfo.For(_job);

    /// <summary>Подключает хранилища, локальные таймеры и тему. При первом показе учитывает настройки видимости.</summary>
    public Dashboard(string professionDirectory, RotationStore rotations, PveStore? pveStore = null,
        ClientObserver? client = null)
    {
        _pveStore = pveStore ?? new PveStore(professionDirectory);
        _moduleFile = new LocalCatalog<ModuleOptions>(
            Path.Combine(Path.GetDirectoryName(_pveStore.FilePath)!, "modules.json"), 65536, ModuleOptions.Check);
        LoadModules();
        _section = _moduleError == null ? StartSection : Section.Modules;
        _client = client ?? new ClientObserver(new ClientSettingsStore(Path.GetDirectoryName(_pveStore.FilePath)!));
        _pveClock.Tick += (_, _) => TickPve(false);
        _pvpStore = new PvpStore(Path.GetDirectoryName(_pveStore.FilePath)!);
        _pvpClock.Tick += (_, _) =>
        {
            if (_match is { Running: true, Waiting: false }) TickMatch(false);
        };
        Unloaded += (_, _) =>
        {
            _clientPanel?.Stop();
            ClosePve();
            CloseMatch();
        };
        _professionDirectory = professionDirectory;
        _profiles = new ProfileStore(professionDirectory);
        _rotations = rotations;
        _character = _profiles.Current();
        _library = _rotations.Load(_character.Name);
        if (_library.Profile.Character != _character.Name)
        {
            string spec = _library.Profiles.FirstOrDefault(p =>
                string.Equals(p.Character, _character.Name, StringComparison.OrdinalIgnoreCase))?.Spec ?? "Основная";
            _library = _library.Open(_character.Name, spec);
        }
        Resources = new ResourceDictionary { Source = new Uri("/ArduionoGamepad;component/Theme.xaml", UriKind.Relative) };
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextBlock.SetFontFamily(this, new FontFamily("Segoe UI"));
        TextBlock.SetFontSize(this, 14);
        TextBlock.SetForeground(this, Paint(Ink));
        Background = Paint(CanvasColor);
        BorderBrush = Paint("#A8B5C6");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Child = _grid;
        foreach (FrameworkElement element in new FrameworkElement[] { _title, _tabs, _modes, _tools, _body, _status })
        {
            Grid.SetRow(element, _grid.RowDefinitions.Count);
            _grid.RowDefinitions.Add(new RowDefinition { Height = element == _body ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            if (element is ContentControl box)
                box.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            _grid.Children.Add(element);
        }
        _body.Id("body");
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width <= 670;
            bool shortTabs = e.NewSize.Width < 790;
            bool compactModes = e.NewSize.Width < 850;
            if (narrow != _narrow || shortTabs != _shortTabs || compactModes != _compactModes)
            {
                _compactModes = compactModes;
                _shortTabs = shortTabs;
                _narrow = narrow;
                Draw();
                Expand();
            }
        };
        Draw();
    }

    // Увеличиваем высоту для длинной страницы, не выходя за доступную рабочую область.
    private void Expand()
    {
        var window = Window.GetWindow(this);
        if (window == null || !window.IsVisible)
            return;
        double target = _narrow ? 885 : InCraft ? 860 : _section switch
        {
            Section.Simulator or Section.Pve or Section.Pvp or Section.Client or Section.Modules => 860, Section.Rotations => 796, _ => 634
        };
        var area = SystemParameters.WorkArea;
        if (window.Height < Math.Min(target, area.Height))
        {
            window.Height = Math.Min(target, area.Height);
            if (window.Top >= area.Top && window.Top < area.Bottom)
                window.Top = Math.Min(window.Top, area.Bottom - window.Height);
        }
    }

    // Обновляем каркас после смены режима или размера, сохраняя открытые формы.
    private void Draw()
    {
        _title.Content = TitleBar();
        _modes.Content = InProfession && _farm == null ? Modes() : null;
        _tools.Content = SessionTools();
        _tabs.Content = Tabs();
        _status.Content = StatusBar();
        DrawBody();
    }

    // Все переходы проходят через проверку видимости и остановку наблюдения при выходе из раздела клиента.
    private void Navigate(Section section)
    {
        // Защищаем также прямые переходы из справки и предупреждений профиля.
        if (!Available(section)) section = Section.Modules;
        if (_section == Section.Client && section != Section.Client)
            _clientPanel?.Stop();
        if (section != Section.Simulator)
            _comparison = null;
        _farm = null;
        _section = section;
        if (InProfession)
            _lastProfession = _section;
        Draw();
        _body.ScrollToTop();
        Expand();
    }

    // Показываем страницу занятия или общую библиотеку. Локальные вкладки добавляются только там, где нужны.
    private void DrawBody()
    {
        var content = _farm ?? SectionContent();
        if (_farm == null && InProfession && !InCraft)
        {
            // При возврате из редактора пользователь остаётся на тех же настройках, обзоре или журнале.
            var links = Switches([("tab.Overview", "Обзор"), ("tab.Settings", "Настройки"),
                ("tab.Journal", "Журнал")], (int)_section, i => Navigate((Section)i), Info.Title + "  ·  Демо");
            content = Stack(links.Space(bottom: 10), content);
        }
        content = ShowFarmNotice(content);
        content.VerticalAlignment = VerticalAlignment.Top;
        SetPageMargin(content);
        _body.Content = content;
    }

    // Когда строка управления отсутствует, компенсируем её отступ у верхнего края содержимого.
    private void SetPageMargin(FrameworkElement content)
    {
        double side = _narrow ? 10 : 18;
        double top = _tools.Content != null ? 0 : _narrow ? 10 : 16;
        content.Margin = new Thickness(side, top, side, _narrow || InProfession ? 10 : 16);
    }

    // При изменении сеанса оставляем текущую форму на месте вместе с несохранённым вводом.
    private void RefreshSessionTools()
    {
        _tools.Content = SessionTools();
        // Остановка извне освобождает строку управления. Оставляем открытые поля и курсор на месте.
        if (_body.Content is FrameworkElement page)
            SetPageMargin(page);
    }

    // Здесь подключается новая страница. Проверки активных сеансов идут раньше обычного выбора раздела.
    private FrameworkElement SectionContent() => _section switch
    {
        _ when OnTrialPage && PvpActive => OtherSession(Section.Pvp, "PvP"),
        _ when OnTrialPage && TrialElsewhere => ReturnToTrial(),
        _ when InCraft => CraftPage(),
        Section.Overview => Overview(),
        Section.Settings => Options(),
        Section.Journal => History(false),
        Section.Rotations => RotationPage(),
        Section.Simulator => Simulator(),
        Section.Pve => PvePage(),
        Section.Pvp when PveActive => ReturnToTrial(),
        Section.Pvp => PvpPage(),
        Section.Client => _clientPanel ??= new ClientWorkspace(_client),
        Section.Style => Guide(),
        Section.Modules => ModuleSettings(),
        _ => throw new InvalidOperationException()
    };

    // Показываем пользователю только ожидаемые ошибки ввода или хранения.
    private void Protect(Action action)
    {
        try { action(); }
        catch (Exception ex) when (IsUserError(ex))
        {
            Message(Host, ex.Message);
            Draw();
        }
    }

    // В шапке всегда оставляем настройки, даже при полностью скрытом меню.
    private Border TitleBar()
    {
        var logo = Frame(Glyph(Icon.Logo, "White", 19), "#1766BA", padding: new Thickness(3));
        logo.VerticalAlignment = VerticalAlignment.Center;
        string description = _farm == null && InProfession && !InCraft && _character.Name == "Альдор" ? "Паладин, 80" : Profile.Spec;
        var who = Txt(_section switch
        {
            Section.Client => _client.Profile.Name,
            Section.Style => "Справка по приложению",
            Section.Modules => "Настройки программы",
            _ => _character.Name + "　 /　 " + description
        }, Muted, 13);
        who.HorizontalAlignment = HorizontalAlignment.Right;
        who.ToolTip = who.Text;
        var options = Btn("Настройки", () => Navigate(Section.Modules), Icon.Settings, "Flat",
            _section == Section.Modules ? Blue : Muted, true).Id("tab.Modules", "Настройки программы");
        options.ToolTip = "Включить или скрыть разделы программы";
        if (_section == Section.Modules)
            AutomationProperties.SetItemStatus(options, "Выбрано");
        var min = Tool("Свернуть", Icon.Minimize, () => Host.WindowState = WindowState.Minimized);
        var close = Tool("Закрыть", Icon.Close, () => Host.Close());
        bool local = _section == Section.Client;
        var tag = Frame(Txt(local ? "Только чтение" : "Демо", local ? "#1C6652" : "#125EAF", 12, true),
            local ? "#D9EFE7" : "#D8E7F9", radius: 5, padding: new Thickness(8, 3, 8, 3));
        tag.VerticalAlignment = VerticalAlignment.Center;
        var row = Row((0, logo.Space(right: 10)), (0, Txt("ArduionoGamepad", strong: true)),
            (0, tag.Space(left: 10)), (-1, who.Space(10, 0, 8)), (0, options.Space(right: 6)), (0, min), (0, close));
        var bar = Frame(row, "#E9EEF5", padding: new Thickness(16, 8, 10, 8));
        bar.CornerRadius = new CornerRadius(9, 9, 0, 0);
        bar.BorderBrush = Paint("#CCD5E0");
        bar.BorderThickness = new Thickness(0, 0, 0, 1);
        bar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                Host.DragMove();
        };
        return bar;
    }

    // В верхней строке только самостоятельные разделы. Выбранная профессия хранится отдельно.
    private bool InProfession => _section is Section.Overview or Section.Settings or Section.Journal;
    private Section _lastProfession = Section.Overview;

    // Создаём кнопки из реестра доступных разделов, отделяя клиент и справку от рабочих страниц.
    private Border Tabs()
    {
        var work = Inline();
        var utilities = Inline();
        var nav = Row((0, work), (-1, new Border()), (0, utilities)).Space(_shortTabs ? 8 : 14, 0, _shortTabs ? 8 : 14);
        foreach (var page in ModuleCatalog.Pages.Where(p => Available(p.Section)))
        {
            bool profession = page.Section == Section.Overview;
            var destination = profession ? _lastProfession : page.Section;
            bool selected = profession ? InProfession : _section == page.Section;
            string color = selected ? "#125EAF" : Ink;
            var tab = Btn(page.Caption, () => Navigate(destination), style: "Tab")
                .Id("tab." + page.Key, page.Caption);
            var label = Txt(page.Caption, color, _shortTabs ? 13 : 14, selected);
            tab.Content = _shortTabs ? label : Inline(Glyph(page.Image, selected ? Blue : Muted, 17).Space(right: 7), label);
            tab.Height = _shortTabs ? 40 : 43;
            tab.Padding = new Thickness(_shortTabs ? 10 : 12, 3, _shortTabs ? 10 : 12, 0);
            tab.BorderBrush = selected ? Paint(Blue) : Brushes.Transparent;
            if (selected)
            {
                tab.Background = Paint("#F2F7FE");
                AutomationProperties.SetItemStatus(tab, "Выбрано");
            }
            var group = page.Section is Section.Client or Section.Style ? utilities : work;
            group.Children.Add(tab);
        }
        var scrolling = new ScrollViewer
        {
            Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        return new Border { BorderBrush = Paint(LineColor), BorderThickness = new Thickness(0, 0, 0, 1), Child = scrolling.Id("tabs") };
    }

    // Явно запущенный пример PvE или PvP остаётся доступен на всех страницах.
    private FrameworkElement? SessionTools()
    {
        if (_farm != null) return null;
        if (PvpActive || _section == Section.Pvp && !PveActive)
            return PvpTools();
        if (PveActive || OnTrialPage && !TrialElsewhere)
            return PveTools();
        if (OnTrialPage)
            return null;
        if (!InProfession)
            return null;
        var profiles = Choice([Info.Profile1, Info.Profile2], Settings.Number - 1, index =>
            Protect(() =>
            {
                _character = _profiles.Change(_character.Name, _job, index + 1);
                Record("Выбран профиль «" + Info.ProfileName(index + 1) + "»");
            })).Id("profession.profile", "Профиль профессии");
        profiles.Height = 37;
        var run = Btn(State switch { DemoState.Running => "Пауза", DemoState.Paused => "Продолжить", _ => "Запуск" },
            () => Command(State == DemoState.Running ? DemoState.Paused : DemoState.Running),
            State == DemoState.Running ? Icon.Pause : Icon.Play, "Primary").Id("profession.run");
        run.MinWidth = 126;
        var stop = Btn("Стоп", () => Command(DemoState.Stopped), Icon.Stop).Id("profession.stop");
        stop.IsEnabled = State != DemoState.Stopped;
        stop.MinWidth = 83;
        var actions = Inline(run, stop.Space(left: 10));
        FrameworkElement place = _narrow ? profiles : Row((0, Txt("Место").Space(right: 10)), (-1, profiles));
        var line = WithFarmButton(place);
        double side = _narrow ? 10 : 18;
        return Row((-1, line), (0, actions.Space(left: 10))).Space(side, 0, side, 10);
    }

    // Для страниц без активного сеанса выводим подпись раздела и источник данных.
    private Border PageStatus()
    {
        var (caption, note) = _farm != null ? ("Профили фарма", "Хранятся на компьютере") : _section switch
        {
            Section.Modules => ("Настройки программы", "Разделы и режимы"),
            Section.Rotations => ("Библиотека ротаций", "Профили хранятся на компьютере"),
            Section.Simulator => ("Симулятор", "Ручные данные · Без отправки команд"),
            Section.Client => ("Только просмотр", "Данные клиента отделены от демо"),
            _ => ("Справка", "Интерфейс №11")
        };
        var info = Txt(note, Muted, 13);
        info.TextAlignment = TextAlignment.Right;
        var row = Row((0, Glyph(_section == Section.Client ? Icon.Display : Icon.Journal, Muted, 16).Space(right: 9)),
            (0, Txt(caption, Ink, 13, true).Id("page.state")), (-1, info.Space(left: 10)));
        var bar = Frame(row, "#E9EEF5", padding: new Thickness(16, 10, 16, 10));
        bar.CornerRadius = new CornerRadius(0, 0, 9, 9);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        bar.BorderBrush = Paint(LineColor);
        return bar;
    }

    // Приоритет имеет текущая тренировка, затем состояние выбранной профессии или страницы.
    private Border StatusBar()
    {
        if (_farm != null) return PageStatus();
        if (PvpActive || _section == Section.Pvp && !PveActive)
            return PvpStatus();
        if (PveActive || OnTrialPage)
            return PveStatus();
        if (!InProfession)
            return PageStatus();
        var (label, color) = State switch
        {
            DemoState.Running => ("Работает", Green),
            DemoState.Paused => ("На паузе", "#B26B09"),
            _ => ("Остановлено", "#788394")
        };
        var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Paint(color) };
        var row = Row((0, dot), (0, Txt(label, Muted, 13, true).Id("profession.state").Space(10, right: 10)),
            (-1, Txt(State == DemoState.Running ? Example.Action : "", Muted, 13).Id("profession.action")),
            (0, Txt("Демонстрационные данные", Muted, 13).Space(left: 10)));
        var bar = Frame(row, "#E9EEF5", padding: new Thickness(16, 10, 16, 10));
        bar.CornerRadius = new CornerRadius(0, 0, 9, 9);
        bar.BorderThickness = new Thickness(0, 1, 0, 0);
        bar.BorderBrush = Paint(LineColor);
        return bar;
    }
}
