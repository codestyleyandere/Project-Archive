using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Черновик параметров PvE. Личные настройки меняются после явного сохранения полной формы.

// При смене вкладки и размера окна оставляем поля черновика на месте.
// Заменяем сохранённый профиль персонажа только после проверки всей формы.
internal sealed partial class PveForm : StackPanel
{
    private readonly PveProfile _profile;
    private readonly Dictionary<string, Control> _controls = [];
    private readonly List<UniformGrid> _grids = [];
    private readonly TextBlock _error = Txt("", Red, 13, wrap: true).Id("pve.form.error");
    private readonly TextBlock _bottomError = Txt("", Red, 13, wrap: true);
    private bool _edited;
    /// <summary>Режим черновика сохраняется независимо от вкладки, на которую перешёл пользователь.</summary>
    public PveMode Mode => _profile.Mode;

    private readonly RouteEditor? _routeEditor;

    /// <summary>Одна рамка с командами и ошибками для настроек сеанса и записи пути.</summary>
    public PveForm(PveProfile profile, Action<bool> finish, RouteEdit routeEdit = RouteEdit.Modify)
    {
        _profile = profile;
        StackPanel Commands(string suffix) => Inline(
            Btn("Отмена", () => finish(false), small: true).Id("pve.cancel" + suffix),
            Btn("Сохранить", () => finish(true), Icon.Check, "Primary", small: true)
                .Id("pve.save" + suffix).Space(left: 7));
        Children.Add(Row((-1, Txt("Параметры · " + profile.Character + " / " + profile.Spec, strong: true, wrap: true)),
            (0, Commands(""))));
        Children.Add(_error.Space(top: 6));
        if (profile.IsRoute)
        {
            _routeEditor = new RouteEditor(profile, routeEdit, MarkEdited);
            Children.Add(_routeEditor);
        }
        else if (profile.Combined)
            LevelFields(profile.Leveling);
        else if (profile.UsesQueue)
            DungeonFields(profile.Dungeon);
        else if (profile.Mode == PveMode.Quest)
            QuestFields(profile.Quest);
        else if (profile.Mode == PveMode.Disenchant)
            SalvageFields(profile.Salvage);
        else
            HuntFields(profile.Mode == PveMode.Skin);
        Children.Add(_bottomError.Space(top: 8));
        var last = Commands(".bottom");
        last.HorizontalAlignment = HorizontalAlignment.Right;
        Children.Add(last.Space(top: 8));
    }

    /// <summary>Меняет число колонок без потери ввода. После исправления убирает прежнее сообщение проверки.</summary>
    public void Adjust(bool narrow, string? message)
    {
        foreach (var grid in _grids)
            grid.Columns = narrow ? 1 : 2;
        if (_edited) message = null;
        _error.Text = _bottomError.Text = message ?? "";
        _error.Visibility = _bottomError.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Группируем связанные поля в карточку и запоминаем её сетку для изменения ширины.
    private void Card(string title, params FrameworkElement[] fields)
    {
        var grid = new UniformGrid();
        _grids.Add(grid);
        foreach (var value in fields)
            grid.Children.Add(value.Space(7, 6, 7, 6));
        Children.Add(PanelBox(Icon.Group, title, grid.Space(7, 5, 7, 7)).Space(top: 12));
    }

    // Убираем сообщение предыдущей проверки, когда пользователь продолжает ввод.
    private void MarkEdited()
    {
        _edited = true;
        _error.Visibility = _bottomError.Visibility = Visibility.Collapsed;
    }

    // Запоминаем поле по ключу для чтения формы, перехода к ошибке и отслеживания изменений.
    private T Keep<T>(string id, T control) where T : Control
    {
        _controls.Add(id, control);
        void Edited(object sender, RoutedEventArgs e) => MarkEdited();
        if (control is CheckBox flag) flag.Click += Edited;
        if (control is TextBox text) text.TextChanged += Edited;
        if (control is ComboBox choice) choice.SelectionChanged += Edited;
        return control.Id("pve.field." + id);
    }

    // Текстовое поле с ограничением длины и стабильным ключом.
    private FrameworkElement Entry(string id, string label, object value, int length = 64) =>
        Field(label, Keep(id, Input(value.ToString()!, length)));
    // Индекс варианта хранится отдельно от его русской подписи.
    private FrameworkElement Option(string id, string label, int selected, params string[] names) =>
        Field(label, Keep(id, Choice(names, selected)));
    // Длинные подписи флажков допускают перенос и доступны средствам автоматизации.
    private CheckBox Flag(string id, string label, bool value)
    {
        var check = Keep(id, Check(label, value));
        check.Content = Txt(label, wrap: true);
        AutomationProperties.SetName(check, label);
        return check;
    }

    // Читаем строку по ключу, который назначен при построении формы.
    private string Value(string id) => ((TextBox)_controls[id]).Text.Trim();
    // Отделяем ошибку целого числа от проверки допустимого диапазона в модели.
    private int Number(string id)
    {
        if (!int.TryParse(Value(id), out int value))
            throw new InvalidDataException($"«{AutomationProperties.GetName(_controls[id])}» — укажите целое число.");
        return value;
    }
    // Возвращаем индекс из списка, порядок которого согласован с моделью.
    private int Index(string id) => ((ComboBox)_controls[id]).SelectedIndex;
    // Проверяем выбранность флажка, а не доступность самого элемента.
    private bool EnabledField(string id) => ((CheckBox)_controls[id]).IsChecked == true;

    // Общие поля зоны и сумок дополняем настройками выбранного вида охоты или шкур.
    private void HuntFields(bool skin)
    {
        HuntPlan h = _profile.Hunt;
        Card("Зона и границы", Entry("zone", "Зона примера", h.Zone),
            Entry("radius", "Радиус, м · 1–500", h.Radius),
            Entry("species", "Виды по приоритету, через запятую", h.Species, 512),
            Entry("exclude", "Исключения, через запятую", h.Exclude, 512));
        var names = (TextBox)_controls["species"];
        void AppendSpecies(string? value)
        {
            if (value == null)
                return;
            names.Text = string.Join(", ", HuntPlan.Names(names.Text + "," + value));
        }
        var lookup = Choice(["Волк", "Рысь", "Кабан"], 0).Id("pve.species", "Поиск по названию");
        lookup.IsTextSearchEnabled = true;
        var add = Btn("Добавить вид", () => AppendSpecies(lookup.SelectedItem as string),
            Icon.Add, small: true).Id("pve.addSpecies");
        var current = Btn("Из цели · Волк", () => AppendSpecies("Волк"), Icon.Target, small: true).Id("pve.addTarget");
        Children.Add(Row((-1, lookup), (0, add.Space(left: 8)), (0, current.Space(left: 8))).Space(top: 8));
        if (!skin)
        {
            Card("Поиск и маршрут",
                Flag("routeOn", "Идти по точкам в пределах зоны", h.FollowRoute),
                Entry("route", "Точки маршрута, через запятую", h.Route, 512),
                Option("empty", "Если нет целей", (int)h.Empty, "Ждать появления", "Следующая точка", "Остановиться"),
                Entry("idle", "Предел простоя, мин · 1–60", h.IdleMinutes),
                Entry("group", "Размер группы до · 1–30", h.GroupLimit),
                Entry("attempts", "Попыток на цель · 1–10", h.MaxAttempts),
                Flag("elite", "Пропускать элитных", h.SkipElite),
                Flag("loot", "Забирать обычную добычу", h.Loot),
                Flag("skin", "Снимать шкуры после боя", h.Skin),
                Flag("fresh", "Распылять только новую добычу по фильтрам", _profile.Salvage.Mode == SalvageMode.Fresh),
                Entry("deaths", "Предел смертей · 1–20", h.DeathLimit));
            Card("Цель фарма", Option("goal", "Остановиться по", (int)h.Goal,
                "Целевым убийствам", "Количеству кожи", "Обычной добыче", "Времени работы"),
                Entry("amount", "Количество · для времени задайте минуты", h.Amount));
        }
        else
            Card("Сбор после боя игрока", Entry("skinGoal", "Цель по коже, ед.", h.SkinGoal),
                Entry("attempts", "Попыток на тушу · 1–10", h.MaxAttempts));
        Card("Общие пределы фарма и шкур",
            Flag("foreign", "Разрешить доступные чужие туши", h.AllowOther),
            Entry("minutes", "Активное время, мин · 1–180", h.Minutes),
            Entry("free", "Свободно мест в примере · 0–200", h.FreeSlots),
            Entry("reserve", "Резерв мест · 0–200", h.Reserve));
    }

    /// <summary>Собирает новую версию параметров только из активной формы. Сохранение выполняет контроллер.</summary>
    public PveProfile Read()
    {
        _edited = false;
        if (_routeEditor != null)
            return _routeEditor.Read();
        if (_profile.Combined)
            return _profile with { Leveling = ReadLevelPlan() };
        if (_profile.UsesQueue)
            return _profile with { Dungeon = ReadDungeon() };
        if (_profile.Mode == PveMode.Quest)
            return _profile with { Quest = ReadQuest() };
        if (_profile.Mode == PveMode.Disenchant)
            return _profile with { Salvage = ReadSalvage() };
        var h = _profile.Hunt with
        {
            Zone = Value("zone"), Radius = Number("radius"), Species = Value("species"), Exclude = Value("exclude"),
            Minutes = Number("minutes"), FreeSlots = Number("free"), Reserve = Number("reserve"),
            AllowOther = EnabledField("foreign"), MaxAttempts = Number("attempts")
        };
        h = _profile.Mode == PveMode.Skin ? h with
        {
            SkinGoal = Number("skinGoal")
        } : h with
        {
            FollowRoute = EnabledField("routeOn"), Route = Value("route"), Empty = (EmptyZone)Index("empty"),
            IdleMinutes = Number("idle"), GroupLimit = Number("group"),
            SkipElite = EnabledField("elite"), Loot = EnabledField("loot"), Skin = EnabledField("skin"),
            DeathLimit = Number("deaths"), Goal = (HuntGoal)Index("goal"), Amount = Number("amount")
        };
        var salvage = _profile.Salvage;
        if (_profile.Mode == PveMode.Hunt)
        {
            if (EnabledField("fresh")) salvage = salvage with { Mode = SalvageMode.Fresh };
            else if (salvage.Mode == SalvageMode.Fresh) salvage = salvage with { Mode = SalvageMode.Off };
        }
        return _profile with { Hunt = h, Salvage = salvage };
    }
}
