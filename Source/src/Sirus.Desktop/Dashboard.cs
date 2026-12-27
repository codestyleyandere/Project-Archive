using Sirus.Core.Host;
using Sirus.Core.Model;

namespace Sirus.Desktop;

internal enum Section { Overview, Settings, Journal, Rotations, Simulator, Pve, Style }

internal sealed partial class Dashboard : Border
{
    private readonly ProfileStore _profiles;
    private readonly string _professionDirectory;
    private readonly RotationStore _rotations;
    private CharacterProfiles _character;
    private Library _library;
    private readonly Grid _grid = new();
    private readonly ScrollViewer _body = Scroll(new Border());
    private readonly ContentControl _title = new(), _modes = new(), _tools = new(), _tabs = new(), _status = new();
    private Profession _job;
    private Section _section;
    private bool _narrow;
    private Window Host => Window.GetWindow(this);
    private ProfileChoice Settings => _character.Get(_job);
    private ProfessionInfo Info => ProfessionInfo.For(_job);

    public Dashboard(string professionDirectory, RotationStore rotations, PveStore? pveStore = null)
    {
        _pveStore = pveStore ?? new PveStore(professionDirectory);
        _pveClock.Tick += (_, _) => TickPve(false);
        Unloaded += (_, _) => ClosePve();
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
        Resources = new ResourceDictionary { Source = new Uri("/Sirus.Desktop;component/Theme.xaml", UriKind.Relative) };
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
        foreach (FrameworkElement element in new FrameworkElement[] { _title, _modes, _tools, _tabs, _body, _status })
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
            if (narrow != _narrow)
            {
                _narrow = narrow;
                Draw();
                Expand();
            }
        };
        Draw();
    }

    private void Expand()
    {
        var window = Window.GetWindow(this);
        if (window == null || !window.IsVisible)
            return;
        double target = _narrow ? 885 : _section switch
        {
            Section.Simulator or Section.Pve => 860, Section.Rotations => 796, _ => 634
        };
        var area = SystemParameters.WorkArea;
        if (window.Height < Math.Min(target, area.Height))
        {
            window.Height = Math.Min(target, area.Height);
            if (window.Top >= area.Top && window.Top < area.Bottom)
                window.Top = Math.Min(window.Top, area.Bottom - window.Height);
        }
    }

    private void Draw()
    {
        _title.Content = TitleBar();
        _modes.Content = Modes();
        _tools.Content = SessionTools();
        _tabs.Content = Tabs();
        _status.Content = StatusBar();
        DrawBody();
    }

    private void Navigate(Section section)
    {
        _section = section;
        _title.Content = TitleBar();
        _tools.Content = SessionTools();
        _status.Content = StatusBar();
        _tabs.Content = Tabs();
        DrawBody();
        _body.ScrollToTop();
        Expand();
    }

    private void DrawBody()
    {
        var content = SectionContent();
        content.VerticalAlignment = VerticalAlignment.Top;
        content.Margin = _narrow ? new Thickness(10) : new Thickness(18, 16, 18, 16);
        _body.Content = content;
    }

    private FrameworkElement SectionContent() => _section switch
    {
        Section.Overview => Overview(),
        Section.Settings => Options(),
        Section.Journal => History(false),
        Section.Rotations => RotationPage(),
        Section.Simulator => Simulator(),
        Section.Pve => PvePage(),
        Section.Style => Guide(),
        _ => throw new InvalidOperationException()
    };

    private void Protect(Action action)
    {
        try { action(); }
        catch (Exception ex) when (IsUserError(ex))
        {
            Message(Host, ex.Message);
            Draw();
        }
    }

    private Border TitleBar()
    {
        var logo = Frame(Glyph(Icon.Logo, "White", 19), "#1766BA", padding: new Thickness(3));
        logo.VerticalAlignment = VerticalAlignment.Center;
        bool editing = _section is Section.Rotations or Section.Simulator or Section.Pve;
        string description = !editing && _character.Name == "Альдор" ? "Паладин, 80" : Profile.Spec;
        var who = Txt(_character.Name + "　 /　 " + description, Muted, 13);
        who.HorizontalAlignment = HorizontalAlignment.Right;
        who.ToolTip = who.Text;
        var min = Tool("Свернуть", Icon.Minimize, () => Host.WindowState = WindowState.Minimized);
        var close = Tool("Закрыть", Icon.Close, () => Host.Close());
        string caption = _section == Section.Pve ? "Sirus　·　PvE" : editing ? "Sirus　·　Ротации" : "Sirus　·　Профессии";
        var row = Row((0, logo.Space(right: 10)), (0, Txt(caption, strong: true)),
            (0, Txt("Демо", Muted, 13).Space(left: 10)), (-1, who.Space(10, 0, 12)), (0, min), (0, close));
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

    private Border Tabs()
    {
        string[] names = ["Обзор", "Настройки", "Журнал", "Ротации", "Симулятор", "PvE", "Стиль интерфейса"];
        var nav = Inline().Space(16, 0, 12);
        foreach (var tab in Enum.GetValues<Section>())
        {
            var b = Btn(names[(int)tab], () => Navigate(tab), style: "Tab").Id("tab." + tab);
            b.Height = _narrow ? 39 : 43;
            b.Padding = new Thickness(_narrow ? 7 : 15, 3, _narrow ? 7 : 15, 0);
            b.BorderBrush = Brushes.Transparent;
            if (tab == _section)
            {
                b.Foreground = Paint("#125EAF");
                b.FontWeight = FontWeights.SemiBold;
                b.BorderBrush = Paint(Blue);
            }
            nav.Children.Add(b.Space(right: 4));
        }
        var scrolling = new ScrollViewer
        {
            Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.White,
            PanningMode = PanningMode.HorizontalOnly
        };
        return new Border { BorderBrush = Paint(LineColor), BorderThickness = new Thickness(0, 1, 0, 1), Child = scrolling };
    }

    private FrameworkElement Modes()
    {
        var grid = new UniformGrid { Columns = 3 };
        foreach (var job in Enum.GetValues<Profession>())
        {
            var info = ProfessionInfo.For(job);
            bool current = _job == job;
            var d = Examples[(int)job];
            var icon = Frame(Glyph((Icon)job, d.Color, 24), d.Tint, padding: new Thickness(5));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var text = Txt(info.Title, current ? "#114F98" : Ink, _narrow ? 12 : 14, strong: true);
            var mode = Btn(info.Title, () => { _job = job; Draw(); }).Id("mode." + job);
            mode.Padding = _narrow ? new Thickness(6, 8, 6, 8) : new Thickness(13, 10, 13, 10);
            mode.Height = _narrow ? 80 : 58;
            mode.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            mode.Content = _narrow ? Stack(icon, text.Space(top: 10)) :
                Row((0, icon.Space(right: 12)), (-1, text), (0, current ? Glyph(Icon.Check, "#114F98", 16) : new Border()));
            if (_narrow)
                text.HorizontalAlignment = HorizontalAlignment.Center;
            mode.BorderThickness = new Thickness(current ? 2 : 1);
            if (current)
            {
                mode.BorderBrush = Paint("#176ACA");
                mode.Background = Paint(Chosen);
            }
            double halfGap = _narrow ? 2 : 5;
            grid.Children.Add(mode.Space(halfGap, right: halfGap));
        }
        return _narrow ? grid.Space(8, 10, 8, 10) : grid.Space(13, 17, 13, 12);
    }

    private FrameworkElement SessionTools()
    {
        if (_section == Section.Pve || PveActive)
            return PveTools();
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
        var line = Row((0, Txt("Профиль").Space(right: 10)), (-1, profiles));
        return _narrow ? Stack(line, actions.Space(top: 10)).Space(10, 10, 10, 10)
            : Row((-1, line), (0, actions.Space(left: 10))).Space(18, 0, 18, 16);
    }

    private Border StatusBar()
    {
        if (_section == Section.Pve || PveActive)
            return PveStatus();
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
