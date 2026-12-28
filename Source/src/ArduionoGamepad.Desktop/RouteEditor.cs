using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>Действие при открытии редактора. Копия всегда сохраняется как отдельный маршрут.</summary>
internal enum RouteEdit { Modify, Create, Copy }

/// <summary>
/// Черновик записи маршрута. Контролы редактируют только этот список точек.
/// Профиль меняется в контроллере после проверки и сохранения всей формы.
/// </summary>
internal sealed class RouteEditor : StackPanel
{
    private readonly PveProfile _profile;
    private readonly RouteBook _book;
    private readonly bool _append, _dungeon;
    private readonly List<Waypoint> _points;
    private readonly TextBox _name, _area, _laps, _minutes;
    private readonly TextBox? _material, _units;
    private readonly CheckBox _loot, _skin;
    private readonly ComboBox _newKind;
    private readonly Button _add;
    private readonly RouteDiagram _map = new(203);
    private readonly ContentControl _inspector = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _count = Txt("", Muted, 13);
    private TextBlock _position = Txt("", Muted, 13);
    private readonly StackPanel _rows = Stack();
    private readonly ScrollViewer _scroll;
    private readonly Action _changed;
    private int _selected = -1;
    // Босс допустим только для пути подземелья.
    private string[] ActionNames => _dungeon ? ["Переход", "Бой", "Босс"] : ["Переход", "Бой"];

    /// <summary>Старый профиль остаётся доступным при отмене, ошибке записи и закрытии формы.</summary>
    public RouteEditor(PveProfile profile, RouteEdit operation, Action changed)
    {
        _profile = profile;
        _changed = changed;
        _dungeon = profile.Mode == PveMode.DungeonRoute;
        _book = profile.Routes;
        _append = operation != RouteEdit.Modify;
        var route = operation == RouteEdit.Create ? null : _book.Active;
        _points = route?.Points.ToList() ?? [];
        _name = Input(operation == RouteEdit.Copy ? CopyName(route!.Name) : route?.Name ?? "", 64).Id("route.name");
        _area = Input(route?.Area ?? (_dungeon ? DungeonPlan.Mine : profile.Hunt.Zone), 64).Id("route.area");
        _laps = Input((route?.Repeats ?? 1).ToString(), 2).Id("route.laps");
        _minutes = Input((route?.Minutes ?? profile.Hunt.Minutes).ToString(), 3).Id("route.minutes");
        _loot = Check("Собирать добычу", route?.Loot ?? true).Id("route.loot");
        _skin = Check("Снимать шкуры", route?.Skin ?? false).Id("route.skin");
        _skin.IsEnabled = _loot.IsChecked == true;
        _loot.Click += (_, _) =>
        {
            _skin.IsEnabled = _loot.IsChecked == true;
            if (!_skin.IsEnabled) _skin.IsChecked = false;
        };
        var fields = Row((-1, Field("Название маршрута", _name)),
            (-1, Field(_dungeon ? "Подземелье" : "Зона", _area).Space(left: 10)),
            (91, Field("Повторы", _laps).Space(left: 10)), (80, Field("Минут", _minutes).Space(left: 10)));
        // У профессий способ сбора фиксирован. Количество задаётся вручную и относится только к демо.
        FrameworkElement options;
        if (profile.IsMaterialRoute)
        {
            bool skin = profile.Mode == PveMode.SkinRoute;
            _loot.IsChecked = true;
            _skin.IsChecked = skin;
            _material = Input(route?.Material ?? (skin ? "Тонкая кожа" : "Льняная ткань"), 64).Id("route.material");
            _units = Input((route?.Units ?? 2).ToString(), 2).Id("route.units");
            options = Row((-1, Field(skin ? "Какая кожа" : "Какая ткань", _material)),
                (169, Field("С одной цели · 1–20", _units).Space(left: 10)));
        }
        else
            options = _dungeon ? _loot : Inline(_loot, _skin.Space(left: 18));
        Children.Add(Frame(Stack(fields, options.Space(top: 10)).Space(14, 10, 14, 12), border: LineColor).Space(top: 10));

        _newKind = Choice(ActionNames, _dungeon ? 0 : 1).Id("route.new.kind", "Действие новой точки");
        _newKind.Width = 114;
        _add = Btn("Добавить", AddAtFreePlace, Icon.Add, small: true).Id("route.add");
        var commands = Inline(Txt("Новая точка", Muted, 13), _newKind.Space(8, right: 8), _add);
        _map.Id("route.canvas");
        _map.Cursor = Cursors.Cross;
        _map.PointAdded += AddPoint;
        _map.PointSelected += Select;
        _map.PointMoved += MoveOnMap;
        _map.Focusable = true;
        _map.KeyDown += Nudge;
        var instructions = Txt("Нажмите на схему, чтобы записать точку. Для перемещения тяните номер мышью или используйте стрелки.",
            Muted, 13, wrap: true);
        var map = Stack(_map, instructions.Space(top: 6));
        var panel = Row((-1, map), (244, _inspector.Space(left: 14)));
        Children.Add(PanelBox(Icon.Route, "Запись пути · демо", panel.Space(14, 10, 14, 10), commands).Space(top: 12));

        _scroll = Scroll(_rows);
        _scroll.MaxHeight = 138;
        Children.Add(PanelBox(Icon.Journal, "Порядок точек", _scroll, _count.Id("route.count")).Space(top: 12));
        AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => _changed()));
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => _changed()));
        Select(_points.Count - 1);
    }

    /// <summary>Ищет свободное имя для копии, сохраняя ограничение длины профиля.</summary>
    private string CopyName(string name)
    {
        string prefix = name[..Math.Min(49, name.Length)].TrimEnd();
        for (int i = 1; ; i++)
        {
            string candidate = prefix + (i == 1 ? " · копия" : $" · копия {i}");
            if (!_book.Items.Any(r => r.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
    }

    /// <summary>Кнопка позволяет записывать путь с клавиатуры. Координаты затем можно уточнить.</summary>
    private void AddAtFreePlace()
    {
        for (int i = 0; i < FarmRoute.MaxPoints; i++)
        {
            int x = 6 + 12 * (i % 8), y = 10 + 26 * (i / 8);
            if (_points.Any(p => p.X == x && p.Y == y)) continue;
            AddPoint(x, y);
            return;
        }
    }

    /// <summary>Точки добавляются в конец в порядке щелчков, даже при повторном посещении участка.</summary>
    private void AddPoint(int x, int y)
    {
        if (_points.Count >= FarmRoute.MaxPoints) return;
        var kind = (WaypointAction)_newKind.SelectedIndex;
        _points.Add(new($"Точка {_points.Count + 1}", x, y, kind, DefaultEnemy(kind)));
        Select(_points.Count - 1);
        _changed();
    }

    // Подставляем стартовое название для нового учебного боя с учётом вида пути.
    private string DefaultEnemy(WaypointAction action) => action switch
    {
        WaypointAction.Travel => "",
        WaypointAction.Boss => "Хранитель",
        _ when _dungeon => "Страж",
        _ when _profile.Mode == PveMode.ClothRoute => "Разбойник",
        _ => HuntPlan.Names(_profile.Hunt.Species).Except(HuntPlan.Names(_profile.Hunt.Exclude),
            StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "Волк"
    };

    /// <summary>Стрелки двигают выделенный номер на единицу, сохраняя пределы учебной схемы.</summary>
    private void Nudge(object sender, KeyEventArgs e)
    {
        if (_selected < 0) return;
        var (dx, dy) = e.Key switch
        {
            Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0)
        };
        if (dx == 0 && dy == 0) return;
        var p = _points[_selected];
        MoveOnMap(_selected, Math.Clamp(p.X + dx, 0, 100), Math.Clamp(p.Y + dy, 0, 100));
        e.Handled = true;
    }

    // Меняем координаты точки, сохраняя её позицию в последовательности.
    private void MoveOnMap(int index, int x, int y)
    {
        _points[index] = _points[index] with { X = x, Y = y };
        _position.Text = $"X {x}   Y {y}";
        _map.InvalidateVisual();
        _changed();
    }

    /// <summary>Меняет место в порядке обхода, оставляя саму точку на прежнем месте схемы.</summary>
    private void Shift(int offset)
    {
        int to = _selected + offset;
        if (to < 0 || to >= _points.Count) return;
        (_points[_selected], _points[to]) = (_points[to], _points[_selected]);
        Select(to);
    }

    // Убираем выбранную точку только из черновика и пересчитываем выбор.
    private void RemovePoint()
    {
        _points.RemoveAt(_selected);
        Select(Math.Min(_selected, _points.Count - 1));
    }

    /// <summary>Перестраиваем правую колонку только при смене точки, сохраняя курсор при вводе текста.</summary>
    private void Select(int index)
    {
        _selected = index;
        _inspector.Content = index < 0 ? Txt("Добавьте первую точку. В маршруте должно быть от 2 до 32 точек." +
            (_dungeon ? " Для похода обязателен босс." : " Для фарма нужен хотя бы один бой."),
            Muted, 13, wrap: true) : Inspector(index);
        RefreshList();
        _scroll.ScrollToVerticalOffset(Math.Max(0, (index - 2) * 34));
    }

    // Показываем редактируемые поля текущей точки, включая противника для боевого действия.
    private FrameworkElement Inspector(int index)
    {
        var point = _points[index];
        var label = Input(point.Label, 64).Id("route.point.name");
        var enemy = Input(point.Enemy, 64).Id("route.point.enemy");
        enemy.IsEnabled = point.Action != WaypointAction.Travel;
        label.TextChanged += (_, _) =>
        {
            _points[index] = _points[index] with { Label = label.Text.Trim() };
            RefreshList();
        };
        enemy.TextChanged += (_, _) =>
        {
            _points[index] = _points[index] with { Enemy = enemy.Text.Trim() };
            RefreshList();
        };
        var kind = Choice(ActionNames, (int)point.Action, i =>
        {
            var action = (WaypointAction)i;
            _points[index] = _points[index] with { Action = action };
            enemy.IsEnabled = action != WaypointAction.Travel;
            enemy.Text = DefaultEnemy(action);
            RefreshList();
            _changed();
        }).Id("route.point.kind");
        var up = Tool("Точка выше", Icon.Up, () => Shift(-1)).Id("route.up");
        var down = Tool("Точка ниже", Icon.Down, () => Shift(1)).Id("route.down");
        var remove = Tool("Удалить точку", Icon.Delete, RemovePoint, Red).Id("route.remove");
        up.IsEnabled = index > 0;
        down.IsEnabled = index + 1 < _points.Count;
        // Новая шапка получает своё поле, чтобы один элемент WPF не оказался в двух контейнерах.
        _position = Txt($"X {point.X}   Y {point.Y}", Muted, 13).Id("route.xy");
        return Stack(Row((-1, Txt($"Точка {index + 1}", strong: true)), (0, _position)),
            Field("Название места", label).Space(top: 6), Field("Действие", kind).Space(top: 6),
            Field("Противник", enemy).Space(top: 6),
            Row((-1, Txt("Порядок", Muted, 13)), (0, Inline(up, down, remove))).Space(top: 5));
    }

    /// <summary>Номер связывает строку с меткой. Список даёт доступ даже к совпадающим координатам.</summary>
    private void RefreshList()
    {
        _map.Show(_points, _selected);
        _count.Text = $"{_points.Count} из {FarmRoute.MaxPoints}";
        _add.IsEnabled = _points.Count < FarmRoute.MaxPoints;
        _rows.Children.Clear();
        for (int i = 0; i < _points.Count; i++)
        {
            int index = i;
            var point = _points[i];
            var button = Btn($"{i + 1}. {point.Label} · {RouteDiagram.ActionName(point.Action)} · {point.Enemy}",
                () => Select(index), style: "Flat").Id("route.row." + i);
            button.Content = RouteDiagram.Line(point, i);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Height = 34;
            if (i == _selected)
            {
                button.Background = Paint(Chosen);
                AutomationProperties.SetItemStatus(button, "Выбрано");
            }
            _rows.Children.Add(button);
        }
    }

    /// <summary>Преобразует черновик в проверяемую копию профиля. Ошибка не закрывает редактор.</summary>
    public PveProfile Read()
    {
        if (!int.TryParse(_laps.Text, out int repeats) || !int.TryParse(_minutes.Text, out int minutes))
            throw new InvalidDataException("Укажите повторы и время целыми числами.");
        var route = new FarmRoute(_name.Text.Trim(), _area.Text.Trim(), repeats, [.. _points])
        {
            Minutes = minutes, Loot = _loot.IsChecked == true, Skin = _skin.IsChecked == true
        };
        if (_material != null && _units != null)
        {
            if (!int.TryParse(_units.Text, out int amount))
                throw new InvalidDataException("Укажите целое количество материала с одной цели.");
            route = route with { Material = _material.Text.Trim(), Units = amount };
        }
        return _profile.WithRoutes(_book.Save(route, _append, _dungeon));
    }
}
