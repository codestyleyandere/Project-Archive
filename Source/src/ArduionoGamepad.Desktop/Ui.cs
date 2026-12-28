global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.Windows.Automation;
global using System.Windows.Controls.Primitives;
global using ArduionoGamepad.Rotations;
global using static ArduionoGamepad.Desktop.Ui;
using System.Windows.Shapes;

namespace ArduionoGamepad.Desktop;

/// <summary>Имена значков связаны с позициями в Paths. Новые значения добавляйте в конец обеих коллекций.</summary>
internal enum Icon
{
    Mining, Herbalism, Fishing, Person, Journal, Pause, Play, Logo, Stop, Rotation, Trial,
    Add, Copy, Edit, Delete, Up, Down, Import, Export, Close, Minimize, Drag, Check, Warning,
    Back, Arrow, Reset, Group, Chevron, Key, Target, Bag, Swords, Display, Help, Skin, Disenchant, Route, Tailor, Settings
}

/// <summary>Общие элементы оформления №11. При изменении размеров проверяйте широкую и узкую компоновку.</summary>
internal static class Ui
{
    /// <summary>Основная палитра текста, состояний, рамок и фона.</summary>
    public const string Ink = "#203047", Muted = "#596D86", Blue = "#1765BC", Chosen = "#EDF5FF",
        Green = "#218559", Amber = "#995D08", Red = "#A23838", LineColor = "#D4DCE7", CanvasColor = "#F5F7FA";

    // Первые восемь значков взяты из эталона №11. Новые контуры дописывайте в порядке перечисления Icon.
    private static readonly string[] Paths =
    [
        "M3 20L15 8M5 5Q14 0 21 16L17 15Q12 7 5 5ZM2 21L6 20 4 17Z",
        "M4 21L16 9M7 18C-1 5 15 7 21 3Q21 22 7 18ZM11 14V10M11 14H16",
        "M2 12Q10 1 17 10L22 6 21 12 22 18 17 14Q10 23 2 12ZM7 11H7.3M11 7Q15 12 11 17",
        "M4 21V18Q4 13 12 13Q20 13 20 18V21M16 7A4 4 0 1 1 8 7A4 4 0 1 1 16 7",
        "M3 4H21V20H3ZM7 9L10 12 7 15M13 15H17",
        "M8 5V19M16 5V19", "M6 4L19 12 6 20Z", "M12 2L15 9 22 12 15 15 12 22 9 15 2 12 9 9Z",
        "M6 6H18V18H6Z", "M3 10A9 9 0 0 1 19 6L21 9M21 4V9H16M21 14A9 9 0 0 1 5 18L3 15M3 20V15H8",
        "M8 3H16M10 3V10L4 19Q3 21 6 21H18Q21 21 20 19L14 10V3M8 14H16",
        "M12 4V20M4 12H20", "M9 8H20V21H9ZM15 5V3H4V16H6",
        "M4 16L16 4Q17 3 18 4L20 6Q21 7 20 8L8 20L3 21ZM14 6L18 10",
        "M3 6H21M9 6V3H15V6M6 6L7 21H17L18 6M10 10V17M14 10V17",
        "M5 12L12 5L19 12M12 5V20", "M5 12L12 19L19 12M12 19V4",
        "M12 3V15M7 10L12 15L17 10M4 16V20H20V16",
        "M12 15V3M7 8L12 3L17 8M4 16V20H20V16", "M5 5L19 19M19 5L5 19", "M4 12H20",
        "M8 5H8.1M8 12H8.1M8 19H8.1M16 5H16.1M16 12H16.1M16 19H16.1",
        "M4 12L10 18L20 6", "M12 3L22 21H2ZM12 10V14M12 17V17.2",
        "M21 12H3L10 5M3 12L10 19", "M3 12H21L14 5M21 12L14 19",
        "M4 11A8 8 0 1 1 6 18M4 5V11H10", "M8 4H4V20H8M16 4H20V20H16M12 8V16M8 12H16",
        "M6 9L12 15L18 9", "M3 5H21V19H3ZM6 9H7M10 9H11M14 9H15M18 9H18.1M8 14H16",
        "M20 12A8 8 0 1 1 4 12A8 8 0 1 1 20 12M12 2V7M12 17V22M2 12H7M17 12H22M12 12H12.1",
        "M5 9Q5 5 9 5H15Q19 5 19 9V20H5ZM9 5V3H15V5M5 12H19M10 12V14H14V12",
        "M3 3L7 4L18 15L15 18L4 7ZM14 19L19 14M17 17L21 21M14 9L19 4L21 3L20 7L16 11M5 14L10 19M7 17L3 21M6 15L9 12M9 18L12 15",
        "M3 4H21V17H3ZM12 17V20M8 20H16",
        "M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12M9 9Q9 6 12 6Q15 6 15 9Q15 11 12 12V14M12 17H12.1",
        "M3 4L8 2Q12 7 16 2L21 4 19 9Q16 12 19 15L21 20 16 22Q12 17 8 22L3 20 5 15Q8 12 5 9ZM9 12H15M12 9V15",
        "M9 3L11 9 17 11 11 13 9 19 7 13 1 11 7 9ZM18 2V8M15 5H21M18 14V22M14 18H22",
        "M8 5A3 3 0 1 1 2 5A3 3 0 1 1 8 5M22 19A3 3 0 1 1 16 19A3 3 0 1 1 22 19M8 5H17A3.5 3.5 0 0 1 17 12H7A3.5 3.5 0 0 0 7 19H16",
        "M5 20L17 3Q20 0 22 3Q23 5 20 7L5 20ZM18 6L20 4M3 5Q12 1 12 8Q12 12 6 12Q1 12 2 17Q3 23 14 20Q21 18 21 13",
        "M4 6H11M15 6H20M4 12H6M10 12H20M4 18H13M17 18H20M15 6A2 2 0 1 1 11 6A2 2 0 1 1 15 6M10 12A2 2 0 1 1 6 12A2 2 0 1 1 10 12M17 18A2 2 0 1 1 13 18A2 2 0 1 1 17 18"
    ];
    private static readonly Dictionary<string, SolidColorBrush> BrushesByName = [];
    /// <summary>Возвращает общую неизменяемую кисть по обозначению цвета.</summary>
    public static SolidColorBrush Paint(string color)
    {
        lock (BrushesByName)
        {
            if (!BrushesByName.TryGetValue(color, out var brush))
            {
                brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
                brush.Freeze();
                BrushesByName.Add(color, brush);
            }
            return brush;
        }
    }

    /// <summary>Масштабирует векторный контур в квадрат нужного размера, сохраняя пропорции.</summary>
    public static Viewbox Glyph(Icon icon, string color = Blue, double size = 18)
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(Paths[(int)icon]), Stroke = Paint(color),
            StrokeThickness = icon == Icon.Drag ? 3.6 : 1.7,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, Fill = icon == Icon.Stop ? Paint(color) : null
        });
        return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    /// <summary>Задаёт стабильный идентификатор для тестов и при необходимости доступную подпись элемента.</summary>
    public static T Id<T>(this T element, string id, string? label = null) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, id);
        if (label != null)
            AutomationProperties.SetName(element, label);
        return element;
    }

    /// <summary>Задаёт внешние отступы в порядке слева, сверху, справа и снизу.</summary>
    public static T Space<T>(this T element, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    /// <summary>Создаёт подпись. Без переноса длинный текст сокращается многоточием.</summary>
    public static TextBlock Txt(string value, string color = Ink, double size = 14, bool strong = false,
        bool wrap = false) => new()
    {
        Text = value, Foreground = Paint(color), FontSize = size,
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
    };

    /// <summary>Собирает элементы друг под другом в порядке аргументов.</summary>
    public static StackPanel Stack(params UIElement[] children)
    {
        var parent = new StackPanel();
        foreach (var child in children)
            parent.Children.Add(child);
        return parent;
    }

    /// <summary>Располагает элементы подряд по горизонтали без растяжения.</summary>
    public static StackPanel Inline(params UIElement[] children)
    {
        var panel = Stack(children);
        panel.Orientation = Orientation.Horizontal;
        panel.VerticalAlignment = VerticalAlignment.Center;
        return panel;
    }

    // Локальная навигация внутри раздела. Состояние выбирается явно и доступно с клавиатуры.
    /// <summary>Формирует локальные вкладки и передаёт выбранный индекс, не вызывая обработчик повторного выбора.</summary>
    public static Grid Switches((string Id, string Label)[] options, int current, Action<int> select, string note,
        int disabled = -1)
    {
        var choices = Inline();
        for (int i = 0; i < options.Length; i++)
        {
            int option = i;
            var button = Btn(options[i].Label, () => { if (current != option) select(option); },
                style: "Flat").Id(options[i].Id);
            button.IsEnabled = i != disabled;
            button.FontSize = 13;
            button.Padding = new Thickness(13, 6, 13, 6);
            if (i == current)
            {
                button.Background = Paint(Chosen);
                button.Foreground = Paint("#125EAF");
                button.FontWeight = FontWeights.SemiBold;
                AutomationProperties.SetItemStatus(button, "Выбрано");
            }
            choices.Children.Add(button);
        }
        var bar = Frame(choices, border: LineColor, padding: new Thickness(2));
        var help = Txt(note, Muted, 13);
        help.TextAlignment = TextAlignment.Right;
        help.ToolTip = note;
        return Row((0, bar), (-1, help.Space(left: 10)));
    }
    // Размер 0 подстраивается под содержимое, отрицательные числа задают доли свободного места.
    /// <summary>
    /// Задаёт колонки. Ноль означает размер по содержимому, положительное число задаёт ширину, отрицательное
    /// задаёт вес.
    /// </summary>
    public static Grid Row(params (double Size, UIElement Item)[] cells)
    {
        var grid = new Grid();
        foreach (var (size, element) in cells)
        {
            Grid.SetColumn(element, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = size == 0 ? GridLength.Auto : size < 0 ? new(-size, GridUnitType.Star) : new(size)
            });
            grid.Children.Add(element);
        }
        return grid;
    }

    /// <summary>Обрамляет содержимое с фоном, радиусом углов и необязательной границей.</summary>
    public static Border Frame(UIElement content, string background = "White", string? border = null,
        double radius = 6, Thickness padding = default) => new()
    {
        Background = Paint(background), BorderBrush = border == null ? null : Paint(border),
        BorderThickness = new Thickness(border == null ? 0 : 1), CornerRadius = new CornerRadius(radius),
        Padding = padding, Child = content
    };

    /// <summary>Стандартная карточка со значком, заголовком и необязательной командой справа.</summary>
    public static Border PanelBox(Icon icon, string title, UIElement content, UIElement? extra = null)
    {
        var head = Row((0, Glyph(icon).Space(right: 8)), (-1, Txt(title, strong: true)),
            (0, extra ?? new Border()));
        var titleBar = Frame(head, "#EDF2F8", padding: new Thickness(14, 9, 14, 9));
        titleBar.CornerRadius = new CornerRadius(5, 5, 0, 0);
        return Frame(Stack(titleBar, content), border: LineColor);
    }

    /// <summary>Создаёт кнопку с текстовой подписью, действием и необязательным значком по общей теме.</summary>
    public static Button Btn(string text, Action click, Icon? icon = null, string? style = null,
        string? color = null, bool small = false)
    {
        var b = new Button { Content = text };
        if (style != null)
            b.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (color != null)
            b.Foreground = Paint(color);
        if (icon is { } picture)
        {
            var glyph = Glyph(picture, color ?? (style == "Primary" ? "White" : Ink), small ? 16 : 18);
            b.Content = text == "" ? glyph : Inline(glyph.Space(right: small ? 5 : 7),
                Txt(text, color ?? (style == "Primary" ? "White" : Ink), small ? 13 : 14));
        }
        if (small)
        {
            b.FontSize = 13;
            b.Padding = new Thickness(8, 5, 8, 5);
        }
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Компактная кнопка без видимого текста сохраняет доступное имя и подсказку.</summary>
    public static Button Tool(string label, Icon icon, Action click, string color = Muted)
    {
        var button = Btn("", click, icon, "Flat", color, true);
        button.ToolTip = label;
        button.Padding = new Thickness(6);
        AutomationProperties.SetName(button, label);
        return button;
    }

    /// <summary>Устанавливает начальное значение флажка до подключения обработчика нажатия.</summary>
    public static CheckBox Check(string text, bool value, Action<bool>? change = null)
    {
        var box = new CheckBox
        {
            IsChecked = value, Content = text, VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(text.Length == 0 ? 0 : 8, 0, 0, 0)
        };
        if (change != null)
            box.Click += (_, _) => change(box.IsChecked == true);
        return box;
    }

    /// <summary>Создаёт список с начальным выбором. Колесо прокручивает страницу, пока список вне фокуса.</summary>
    public static ComboBox Choice(IEnumerable<string> items, int index, Action<int>? change = null)
    {
        var box = new ComboBox { ItemsSource = items.ToArray(), SelectedIndex = index, VerticalAlignment = VerticalAlignment.Center };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                box.ToolTip = box.SelectedItem;
                change?.Invoke(box.SelectedIndex);
            }
        };
        box.ToolTip = box.SelectedItem;
        box.PreviewMouseWheel += (_, e) =>
        {
            if (box.IsDropDownOpen || box.IsKeyboardFocusWithin)
                return;
            e.Handled = true;
            if (box.Parent is UIElement parent)
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    { RoutedEvent = UIElement.MouseWheelEvent });
        };
        return box;
    }

    /// <summary>Ограничивает длину однострочного ввода. Содержимое проверяется при чтении формы.</summary>
    public static TextBox Input(string value, int length = RotationValidation.NameLength) =>
        new() { Text = value, MaxLength = length, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Объединяет подпись и связанное с ней поле по вертикали.</summary>
    public static StackPanel Field(string label, FrameworkElement control)
    {
        AutomationProperties.SetName(control, label);
        return Stack(Txt(label, Muted, 13).Space(bottom: 5), control);
    }

    /// <summary>Тонкая линия между строками одной карточки.</summary>
    public static Border Divider() => new() { Height = 1, Background = Paint("#EDF0F5") };
    /// <summary>Общая вертикальная прокрутка для содержимого окна.</summary>
    public static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false,
        PanningMode = PanningMode.VerticalOnly
    };

    /// <summary>Отделяет ожидаемые ошибки файла и ввода от ошибок программирования.</summary>
    public static bool IsUserError(Exception ex) => ex is IOException or InvalidDataException or
        ArgumentException or UnauthorizedAccessException or NotSupportedException;

    /// <summary>Показывает ошибку в контексте родительского окна.</summary>
    public static void Message(Window owner, string text) =>
        MessageBox.Show(owner, text, "ArduionoGamepad · Демо", MessageBoxButton.OK, MessageBoxImage.Warning);
}
