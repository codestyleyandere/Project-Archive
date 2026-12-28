using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>Связь карточек профессий с базовыми примерами и тренировками на базе PvE.</summary>
internal sealed partial class Dashboard
{
    // Для шкур и распыления используем существующие проверки, журнал и отчёты.
    // Формат трёх профилей консольного приложения при этом не меняется.
    private PveMode? _craft;
    private bool _craftJournal;
    // Показываем одну из трёх профессий с расширенными настройками.
    private bool InCraft => InProfession && _craft.HasValue;
    // Страница пользуется общим контроллером тренировок PvE.
    private bool OnTrialPage => InCraft || _section == Section.Pve;
    // Карточка шкур одна. Она запоминает последний способ сбора этого персонажа.
    private PveMode SelectedCraft => _craft == PveMode.Skin && StoredPlan.SkinByRoute ? PveMode.SkinRoute : _craft!.Value;
    // Принадлежность режима карточке определяется реестром, включая второй способ снятия шкур.
    private static bool IsCraft(PveMode mode) => ModuleCatalog.ForCraft(mode) != null;
    // Подпись карточки берётся из общего реестра независимо от способа сбора.
    private static string CraftName(PveMode mode) => ModuleCatalog.ForCraft(mode)!.Name;

    // Активный сеанс или черновик другой страницы требует возврата вместо открытия новой формы.
    private bool TrialElsewhere => (PveActive || _pveForm != null) &&
        (InCraft ? Plan.Mode != SelectedCraft : IsCraft(Plan.Mode));

    // Возврат с другой страницы ничего не запускает и не завершает черновик.
    private void ShowTrial()
    {
        var mode = Plan.Mode;
        if (IsCraft(mode))
        {
            _craft = mode == PveMode.SkinRoute ? PveMode.Skin : mode;
            _craftJournal = false;
            Navigate(_lastProfession);
        }
        else
            Navigate(Section.Pve);
    }

    // Явно показываем причину, по которой вторая задача пока недоступна.
    private Border ReturnToTrial()
    {
        var mode = Plan.Mode;
        string name = IsCraft(mode) ? CraftName(mode) : "PvE";
        string message = PveActive ? "Завершите текущий сеанс перед запуском другого." :
            "Сохраните или отмените изменения в открытой форме.";
        return PanelBox(Icon.Pause, (PveActive ? "Сеанс · " : "Параметры · ") + name,
            Row((-1, Txt(message, Muted, wrap: true)),
                (0, Btn("Вернуться", ShowTrial, Icon.Back).Id("session.return").Space(left: 10))).Space(14, 14, 14, 14));
    }

    // При узком окне оставляем место для названия в две строки под значком.
    private FrameworkElement Modes()
    {
        var jobs = VisibleJobs;
        var grid = new UniformGrid { Columns = jobs.Length };
        void Add(string id, string name, Icon glyph, string color, string tint, bool selected, Action choose)
        {
            bool compact = _compactModes;
            double size = compact ? 23 : 21;
            var icon = Frame(Glyph(glyph, color, size), tint, padding: new Thickness(3));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var text = Txt(name, selected ? "#114F98" : Ink, compact ? 12 : 13, strong: true, wrap: true);
            text.TextAlignment = TextAlignment.Center;
            var mode = Btn(name, () =>
            {
                choose();
                _craftJournal = false;
                Navigate(_lastProfession);
            }).Id("mode." + id);
            mode.Padding = new Thickness(2);
            mode.Height = compact ? 73 : 54;
            mode.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var top = new Grid();
            top.Children.Add(icon);
            if (selected)
            {
                var check = Glyph(Icon.Check, "#114F98", 14).Space(right: 5);
                check.HorizontalAlignment = HorizontalAlignment.Right;
                top.Children.Add(check);
            }
            mode.Content = Stack(top, text.Space(top: compact ? 3 : 1));
            mode.BorderThickness = new Thickness(selected ? 2 : 1);
            if (selected)
            {
                mode.BorderBrush = Paint("#176ACA");
                mode.Background = Paint(Chosen);
                AutomationProperties.SetItemStatus(mode, "Выбрано");
            }
            double gap = _narrow ? 2 : 4;
            grid.Children.Add(mode.Space(gap, right: gap));
        }
        foreach (var job in jobs)
        {
            bool current = _craft != null ? job.Craft == _craft : job.Basic == _job;
            Add(job.Id, job.Name, job.Image, job.Color, job.Tint, current, () => SelectJob(job));
        }
        return _narrow ? grid.Space(8, 10, 8, 10) : grid.Space(14, 10, 14, 10);
    }

    // Данные профиля, партии и журнала остаются у единственного контроллера сеансов.
    private FrameworkElement CraftPage()
    {
        if (_pveForm != null)
            return PvePage();
        var tabs = Switches([("tab.Overview", "Обзор"), ("tab.Settings", "Настройки"),
            ("tab.Journal", "Журнал")], _craftJournal ? 2 : 0, index =>
        {
            _craftJournal = false;
            if (index == 1)
                EditPve(routeEdit: Plan.IsRoute && Plan.Routes.Active == null ? RouteEdit.Create : RouteEdit.Modify);
            else
            {
                _craftJournal = index == 2;
                DrawBody();
                _body.ScrollToTop();
            }
        }, CraftName(Plan.Mode) + "  ·  Демо", disabled: PveActive || _pveLoadError != null ? 1 : -1);
        return Stack(tabs.Space(bottom: 10), _craftJournal ? PveLog() : PvePage());
    }
}
