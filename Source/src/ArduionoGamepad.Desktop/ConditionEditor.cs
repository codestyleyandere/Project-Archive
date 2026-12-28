using System.Collections.Immutable;
using System.Globalization;
using Expression = ArduionoGamepad.Rotations.Expression;

namespace ArduionoGamepad.Desktop;

// Редактор дерева И, ИЛИ и НЕ. При смене типа условия сохраняются только подходящие для него поля.

internal sealed class GroupEditor : Border
{
    private readonly ComboBox _join;
    private readonly CheckBox _not;
    private readonly int _depth;
    private readonly StackPanel _rows = Stack();
    private readonly TextBlock _empty;

    /// <summary>Создаёт вложенную группу с выбранным объединением. Для корня удаление недоступно.</summary>
    public GroupEditor(Group group, int depth, Action? remove)
    {
        _depth = depth;
        Background = Paint(depth % 2 == 0 ? "White" : "#F5F8FC");
        BorderBrush = Paint(depth == 0 ? LineColor : "#B4CCE9");
        BorderThickness = new Thickness(depth == 0 ? 1 : 3, 1, 1, 1);
        CornerRadius = new CornerRadius(6);
        Padding = new Thickness(depth == 0 ? 12 : 7, 10, depth == 0 ? 12 : 7, 10);
        _join = Choice(["И · все", "ИЛИ · любое"], (int)group.Join).Id("group.join", "Связь условий");
        _not = Check("НЕ", group.Negated).Id("group.not", "Отрицание группы");
        var addTest = Btn("Условие", () => Add(new Test(Metric.PlayerHealth, Compare.AtMost, 35), true),
            Icon.Add, small: true).Id("group.test");
        var addGroup = Btn("Группа", () => Add(new Group(Join.Any,
            [new Test(Metric.InCombat, Compare.Equal, 1)]), true), Icon.Group, small: true).Id("group.add");
        addGroup.IsEnabled = depth + 1 < RotationValidation.MaxDepth;
        if (!addGroup.IsEnabled)
            addGroup.ToolTip = "Достигнута максимальная глубина групп";
        var head = Row((0, _not.Space(right: 10)), (143, _join), (-1, new Border()),
            (0, addTest.Space(left: 5)), (0, addGroup.Space(left: 5)),
            (0, remove == null ? new Border() : Tool("Удалить группу", Icon.Delete, remove, Red).Id("group.remove").Space(left: 4)));
        _empty = Txt(depth == 0 ? "Без условий. Будут проверены доступность способности и цель."
            : "Пустая группа. Добавьте условие или удалите группу.", Muted, 13, wrap: true).Space(top: 12);
        Child = Stack(head, _rows, _empty);
        foreach (var node in group.Children)
            Add(node, false);
        UpdateEmpty();
    }

    // Отличаем пустое правило без дополнительных условий от незавершённой вложенной группы.
    private void UpdateEmpty()
    {
        bool empty = _rows.Children.Count == 0;
        _empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        _join.IsEnabled = _not.IsEnabled = !empty;
        if (empty)
        {
            _join.SelectedIndex = 0;
            _not.IsChecked = false;
        }
    }

    // Для простого условия и подгруппы создаём разные редакторы. Новый узел можно сразу показать пользователю.
    private void Add(Expression node, bool show)
    {
        FrameworkElement? row = null;
        void Remove()
        {
            _rows.Children.Remove(row!);
            UpdateEmpty();
        }
        row = node switch
        {
            Group group => new GroupEditor(group, _depth + 1, Remove),
            Test test => new ConditionEditor(test, Remove),
            _ => throw new ArgumentException("Неизвестное условие.")
        };
        _rows.Children.Add(row.Space(top: 10));
        UpdateEmpty();
        if (show)
            row.Dispatcher.BeginInvoke(() => row.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Собирает группу из текущих контролов в исходном порядке вместе с отрицанием.</summary>
    public Group Read()
    {
        var nodes = ImmutableArray.CreateBuilder<Expression>();
        foreach (FrameworkElement editor in _rows.Children)
            nodes.Add(editor is GroupEditor group ? group.Read() : ((ConditionEditor)editor).Read());
        return new Group((Join)_join.SelectedIndex, nodes.ToImmutable(), _not.IsChecked == true);
    }
}

/// <summary>Редактор одного условия. Состав полей зависит от выбранного показателя.</summary>
internal sealed class ConditionEditor : StackPanel
{
    private readonly ComboBox _metric;
    private readonly ComboBox _compare;
    private readonly CheckBox _not;
    private readonly ContentControl _value = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly ContentControl _details = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _name = Input("").Id("test.name");
    private readonly ComboBox _unit = Choice(Enum.GetValues<Unit>().Select(x => x.Label()), 0).Id("test.unit", "На ком эффект");
    private TextBox? _number;
    private ComboBox? _choice;
    // Текущий показатель определяет допустимые сравнения и единицы.
    private Metric Selected => (Metric)_metric.SelectedIndex;

    /// <summary>Восстанавливает одно условие и связывает удаление с родительской группой.</summary>
    public ConditionEditor(Test test, Action remove)
    {
        _not = Check("НЕ", test.Negated).Id("test.not", "Отрицание условия");
        _metric = Choice(Enum.GetValues<Metric>().Select(x => x.Info().Label), (int)test.Metric)
            .Id("test.metric", "Условие");
        _compare = Choice([], -1).Id("test.operator", "Сравнение");
        _name.Text = test.Name;
        _unit.SelectedIndex = (int)test.Unit;
        _metric.SelectionChanged += (_, _) => Configure(null);
        var main = Row((0, _not.Space(right: 10)), (-1, _metric), (72, _compare.Space(left: 6)),
            (158, _value.Space(left: 6)), (0, Tool("Удалить условие", Icon.Close, remove).Id("test.remove").Space(left: 4)));
        Children.Add(Divider().Space(bottom: 10));
        Children.Add(main);
        Children.Add(_details);
        Configure(test);
    }

    // Скрываем ненужные поля при смене показателя и выбираем числовой ввод либо готовые варианты.
    private void Configure(Test? source)
    {
        var metric = Selected;
        var info = metric.Info();
        _compare.ItemsSource = Enum.GetValues<Compare>().Take(metric.IsChoice() ? 2 : 6).Select(x => x.Symbol()).ToArray();
        _compare.SelectedIndex = (int)(source?.Operator ?? (metric.IsChoice() ? Compare.Equal : Compare.AtLeast));
        _choice = null;
        _number = null;
        decimal value = source?.Value ?? (metric.IsChoice() ? 1 : 0);
        if (metric.IsChoice())
        {
            string[] items = info.Flag ? ["Нет", "Да"] : Enum.GetValues<TargetKind>().Select(x => x.Label()).ToArray();
            _choice = Choice(items, (int)value).Id("test.value", "Значение");
            _value.Content = _choice;
        }
        else
        {
            _number = Input(value.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")), 10).Id("test.value", "Значение");
            _number.ToolTip = $"0–{info.Max}{info.Suffix}";
            _value.Content = Row((-1, _number), (0, Txt(info.Suffix, Muted).Space(left: 5)));
        }

        // Освобождаем поля названия и цели от старого контейнера перед повторной компоновкой.
        if (_details.Content is Grid previous)
            previous.Children.Clear();
        _details.Content = null;
        if (metric.NeedsName())
        {
            string label = metric == Metric.Ready ? "Способность" : "Эффект";
            AutomationProperties.SetName(_name, label);
            var detail = Row((0, Txt(label, Muted, 13).Space(right: 8)), (-1, _name),
                (metric.IsEffect() ? 160 : 0, metric.IsEffect() ? _unit.Space(left: 8) : new Border()));
            _details.Content = detail.Space(0, 7, 32);
        }
    }

    /// <summary>Собирает одно условие из актуальных полей с проверкой порога и названия.</summary>
    public Test Read()
    {
        var m = Selected;
        return new Test(m, (Compare)_compare.SelectedIndex,
            _choice?.SelectedIndex ?? EditDialog.Number(_number!, m),
            m.NeedsName() ? _name.Text.Trim().Normalize() : "",
            m.IsEffect() ? (Unit)_unit.SelectedIndex : Unit.Self, _not.IsChecked == true);
    }
}
