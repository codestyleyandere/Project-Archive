using System.Windows.Threading;

namespace ArduionoGamepad.Desktop;

// Два способа изменить порядок правил, мышью и кнопками. Первый подходящий приоритет проверяется раньше остальных.

internal sealed partial class Dashboard
{
    // Строка правила связывает его текущий индекс, доступность и команды редактирования.
    private Border RuleLine(Rotation rotation, int index)
    {
        var rule = rotation.Rules[index];
        var grip = Frame(Glyph(Icon.Drag, "#7086A1", 19), "Transparent", padding: new Thickness(2, 13, 2, 13))
            .Id($"grip.{index}", "Перетащите для смены приоритета");
        grip.ToolTip = "Перетащите для смены приоритета";
        grip.Cursor = Cursors.SizeNS;
        grip.Focusable = true;
        var active = Check("", rule.Enabled, value =>
            Protect(() => ChangeRotation(rotation.Set(index, rule with { Enabled = value }))))
            .Id($"enabled.{index}", $"Включить правило {index + 1}");
        var name = Txt(rule.Ability, rule.Enabled ? Ink : Muted, strong: true);
        if (!rule.Enabled)
            name.TextDecorations = TextDecorations.Strikethrough;
        name.ToolTip = rule.Ability;
        var condition = Txt(rule.When.Describe(), Muted, 13);
        condition.ToolTip = Txt(condition.Text, wrap: true);
        ((TextBlock)condition.ToolTip).MaxWidth = 450;
        var key = Frame(Txt(rule.Key, "#114F98", 13, true), Chosen, "#CADCF2", 4, new Thickness(7, 2, 7, 2));
        key.MaxWidth = 92;
        key.ToolTip = rule.Key;
        key.HorizontalAlignment = HorizontalAlignment.Left;
        var text = Stack(Row((-1, name), (0, Txt(rule.Aim.Label(), Muted, 13).Space(8, right: 12)), (0, key)),
            condition.Space(top: 2));
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Cursor = Cursors.Hand;
        text.Background = Brushes.Transparent;
        text.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            EditRule(index);
        };
        var up = Tool("Выше", Icon.Up, () => Reorder(index, index - 1)).Id($"up.{index}");
        var down = Tool("Ниже", Icon.Down, () => Reorder(index, index + 1)).Id($"down.{index}");
        up.IsEnabled = index > 0;
        down.IsEnabled = index < rotation.Rules.Length - 1;
        var controls = Inline(up, down,
            Tool("Изменить правило", Icon.Edit, () => EditRule(index), Blue).Id($"edit.{index}"),
            Tool("Удалить правило", Icon.Delete, () => DeleteRule(index), Red).Id($"remove.{index}"));
        var number = Txt($"{index + 1}", Muted, 13, true);
        number.TextAlignment = TextAlignment.Center;
        var line = Row((26, grip), (29, number), (28, active), (-1, text), (0, controls.Space(left: 10)));
        var row = Frame(line, "White", "Transparent", 5, new Thickness(6, 6, 8, 6))
            .Id($"priority.{index}", $"Приоритет {index + 1} · {rule.Ability}");
        row.BorderThickness = new Thickness(0, 2, 0, 2);
        row.MouseEnter += (_, _) => row.Background = Paint("#F5F9FD");
        row.MouseLeave += (_, _) => row.Background = Brushes.White;
        EnableDragging(grip, row, index);
        return row;
    }

    // Переставляем исходную строку один раз и сохраняем новый порядок приоритетов.
    private void Reorder(int from, int to)
    {
        if (from == to)
            return;
        Protect(() =>
        {
            SaveProfile(Profile.Update(Active!.Move(from, to)), "Порядок сохранён");
            var rows = CurrentRows();
            rows[to].Dispatcher.BeginInvoke(() => rows[to].BringIntoView(), DispatcherPriority.Loaded);
        });
    }

    // Учитываем только строки правил, исключая декоративные разделители.
    private Border[] CurrentRows()
    {
        return _priorityRows!.Children.OfType<Border>()
            .Where(x => AutomationProperties.GetAutomationId(x).StartsWith("priority.", StringComparison.Ordinal))
            .ToArray();
    }

    private StackPanel? _priorityRows;

    // Перетаскивание остаётся в этом окне. Правило получает приоритет строки под курсором.
    private void EnableDragging(Border grip, Border row, int from)
    {
        Border? highlight = null;
        Border[] rows = [];
        int destination = from;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        void Clear()
        {
            if (highlight != null)
            {
                highlight.BorderBrush = Brushes.Transparent;
                highlight = null;
            }
        }
        void Update()
        {
            var pt = Mouse.GetPosition(_body);
            if (pt.Y < 28)
                _body.ScrollToVerticalOffset(_body.VerticalOffset - 18);
            else if (pt.Y > _body.ActualHeight - 28)
                _body.ScrollToVerticalOffset(_body.VerticalOffset + 18);
            Clear();
            destination = from;
            if (pt.X < 0 || pt.X >= _body.ActualWidth)
                return;
            int index = Array.FindIndex(rows, item => Mouse.GetPosition(item).Y < item.ActualHeight);
            destination = index < 0 ? rows.Length - 1 : index;
            if (destination != from)
            {
                highlight = rows[destination];
                highlight.BorderBrush = Paint(Blue);
            }
        }

        timer.Tick += (_, _) => Update();
        grip.MouseLeftButtonDown += (_, e) =>
        {
            rows = CurrentRows();
            if (rows.Length < 2 || !grip.CaptureMouse())
                return;
            grip.Focus();
            destination = from;
            row.Opacity = .55;
            timer.Start();
            e.Handled = true;
        };
        grip.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && grip.IsMouseCaptured)
            {
                grip.ReleaseMouseCapture();
                e.Handled = true;
            }
        };
        grip.MouseMove += (_, _) =>
        {
            if (grip.IsMouseCaptured)
                Update();
        };
        grip.MouseLeftButtonUp += (_, e) =>
        {
            if (!grip.IsMouseCaptured)
                return;
            Update();
            grip.ReleaseMouseCapture();
            Reorder(from, destination);
            e.Handled = true;
        };
        grip.LostMouseCapture += (_, _) =>
        {
            timer.Stop();
            row.Opacity = 1;
            rows = [];
            Clear();
        };
    }
}
