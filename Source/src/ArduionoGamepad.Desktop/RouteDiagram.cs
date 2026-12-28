using System.Globalization;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>
/// Условная схема пути. Положение точки задаётся долей рабочей области, поэтому
/// изменение ширины окна не меняет сохранённые значения. В просмотре ввод выключен.
/// </summary>
internal sealed class RouteDiagram : FrameworkElement
{
    private const double Padding = 17;
    private IReadOnlyList<Waypoint> _points = [];
    private int _selected = -1;
    private int _dragIndex = -1;

    // Редактор подписывается на эти события. Сама схема никогда не записывает файл.
    internal event Action<int, int>? PointAdded;
    internal event Action<int>? PointSelected;
    internal event Action<int, int, int>? PointMoved;

    /// <summary>Высоту задаёт страница. Поля по краям защищают номера от обрезки.</summary>
    public RouteDiagram(double height)
    {
        Height = height;
        ClipToBounds = true;
        AutomationProperties.SetName(this, "Учебная схема маршрута");
    }

    /// <summary>Для просмотра передайте индекс текущего шага, для редактирования — выделенной точки.</summary>
    internal void Show(IReadOnlyList<Waypoint> points, int selected)
    {
        _points = points;
        _selected = selected;
        InvalidateVisual();
    }

    /// <summary>Цвет показывает действие. Те же сведения всегда дублируются текстом в списке.</summary>
    internal static string ColorOf(WaypointAction action) => action switch
    {
        WaypointAction.Travel => Blue, WaypointAction.Fight => "#A15B12", _ => "#7347A3"
    };

    // Используем одинаковые названия действий в строках списка и на схеме.
    internal static string ActionName(WaypointAction action) => action switch
    {
        WaypointAction.Travel => "Переход", WaypointAction.Fight => "Бой", _ => "Босс"
    };

    /// <summary>Одинаковая подпись используется в списке редактора и при прохождении пути.</summary>
    internal static Grid Line(Waypoint point, int index)
    {
        var title = Txt(point.Label, Ink, 13, true);
        title.ToolTip = point.Label;
        var enemy = Txt(point.Enemy, Muted, 13);
        enemy.ToolTip = point.Enemy;
        return Row((30, Txt((index + 1).ToString(), Blue, 13, true)),
            (-1, title.Space(right: 6)), (75, Txt(ActionName(point.Action), ColorOf(point.Action), 13)), (-1, enemy));
    }

    // У редактора и просмотра одна система координат и одинаковое начало отсчёта.
    private Point Project(Waypoint point) => new(Padding + (ActualWidth - Padding * 2) * point.X / 100,
        Padding + (ActualHeight - Padding * 2) * point.Y / 100);

    // Возвращаем координату в пределах 0–100 независимо от размеров окна и отступов.
    private static int Coordinate(double position, double size) =>
        (int)Math.Round(Math.Clamp((position - Padding) / Math.Max(1, size - Padding * 2), 0, 1) * 100);

    /// <summary>Номера рисуются поверх линий. Выбранная точка видна и при повторном посещении места.</summary>
    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        drawing.DrawRoundedRectangle(Paint("#F5F8FC"), new Pen(Paint(LineColor), 1),
            new Rect(0, 0, ActualWidth, ActualHeight), 5, 5);
        var guide = new Pen(Paint("#E3EBF4"), 1);
        for (int i = 1; i < 8; i++)
        {
            double x = ActualWidth * i / 8;
            drawing.DrawLine(guide, new Point(x, 0), new Point(x, ActualHeight));
            if (i % 2 == 0)
            {
                double y = ActualHeight * i / 8;
                drawing.DrawLine(guide, new Point(0, y), new Point(ActualWidth, y));
            }
        }
        var line = new Pen(Paint("#6295CC"), 2);
        for (int i = 1; i < _points.Count; i++)
            drawing.DrawLine(line, Project(_points[i - 1]), Project(_points[i]));
        for (int i = 0; i < _points.Count; i++)
            if (i != _selected) DrawMarker(drawing, i);
        if (_selected >= 0 && _selected < _points.Count)
            DrawMarker(drawing, _selected);
    }

    // Сохраняем видимый номер точки и отдельное выделение активного элемента.
    private void DrawMarker(DrawingContext drawing, int index)
    {
        var point = _points[index];
        var center = Project(point);
        if (index == _selected)
            drawing.DrawEllipse(Brushes.White, new Pen(Paint(Blue), 2), center, 14, 14);
        drawing.DrawEllipse(Paint(ColorOf(point.Action)), new Pen(Brushes.White, 1), center, 11, 11);
        var label = new FormattedText((index + 1).ToString(), CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                FontWeights.SemiBold, FontStretches.Normal), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
    }

    /// <summary>Щелчок по номеру выбирает его. Щелчок по свободному месту создаёт новую точку.</summary>
    internal int SelectOrAdd(Point place)
    {
        for (int i = _points.Count - 1; i >= 0; i--)
        {
            if ((Project(_points[i]) - place).Length > 12) continue;
            PointSelected?.Invoke(i);
            return i;
        }
        PointAdded?.Invoke(Coordinate(place.X, ActualWidth), Coordinate(place.Y, ActualHeight));
        return -1;
    }

    /// <summary>Захватываем мышь при перемещении, чтобы выход курсора за рамку не прерывал жест.</summary>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (PointAdded == null) return;
        Focus();
        _dragIndex = SelectOrAdd(e.GetPosition(this));
        if (_dragIndex >= 0) CaptureMouse();
        e.Handled = true;
    }

    /// <summary>Во время перетаскивания передаём редактору новые координаты только выбранной точки.</summary>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragIndex < 0 || !IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(this);
        PointMoved?.Invoke(_dragIndex, Coordinate(p.X, ActualWidth), Coordinate(p.Y, ActualHeight));
    }

    /// <summary>Завершаем перетаскивание и освобождаем захват указателя.</summary>
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragIndex = -1;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }
}
