global using System.IO;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.Windows.Automation;
global using System.Windows.Controls.Primitives;
global using Sirus.Rotations;
global using static Sirus.Desktop.Ui;
using System.Windows.Shapes;

namespace Sirus.Desktop;

internal enum Icon
{
    Mining, Herbalism, Fishing, Person, Journal, Pause, Play, Logo, Stop, Rotation, Trial,
    Add, Copy, Edit, Delete, Up, Down, Import, Export, Close, Minimize, Drag, Check, Warning,
    Back, Arrow, Reset, Group, Chevron, Key, Target
}

internal static class Ui
{
    public const string Ink = "#203047", Muted = "#596D86", Blue = "#1765BC", Chosen = "#EDF5FF",
        Green = "#218559", Amber = "#995D08", Red = "#A23838", LineColor = "#D4DCE7", CanvasColor = "#F5F7FA";

    // The first eight geometries use the 24-unit paths of the reference window.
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
        "M20 12A8 8 0 1 1 4 12A8 8 0 1 1 20 12M12 2V7M12 17V22M2 12H7M17 12H22M12 12H12.1"
    ];
    private static readonly Dictionary<string, SolidColorBrush> BrushesByName = [];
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

    public static T Id<T>(this T element, string id, string? label = null) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, id);
        if (label != null)
            AutomationProperties.SetName(element, label);
        return element;
    }

    public static T Space<T>(this T element, double left = 0, double top = 0, double right = 0, double bottom = 0)
        where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    public static TextBlock Txt(string value, string color = Ink, double size = 14, bool strong = false,
        bool wrap = false) => new()
    {
        Text = value, Foreground = Paint(color), FontSize = size,
        FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
    };

    public static StackPanel Stack(params UIElement[] children)
    {
        var parent = new StackPanel();
        foreach (var child in children)
            parent.Children.Add(child);
        return parent;
    }

    public static StackPanel Inline(params UIElement[] children)
    {
        var panel = Stack(children);
        panel.Orientation = Orientation.Horizontal;
        panel.VerticalAlignment = VerticalAlignment.Center;
        return panel;
    }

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

    public static Border Frame(UIElement content, string background = "White", string? border = null,
        double radius = 6, Thickness padding = default) => new()
    {
        Background = Paint(background), BorderBrush = border == null ? null : Paint(border),
        BorderThickness = new Thickness(border == null ? 0 : 1), CornerRadius = new CornerRadius(radius),
        Padding = padding, Child = content
    };

    public static Border PanelBox(Icon icon, string title, UIElement content, UIElement? extra = null)
    {
        var head = Row((0, Glyph(icon).Space(right: 8)), (-1, Txt(title, strong: true)),
            (0, extra ?? new Border()));
        var titleBar = Frame(head, "#EDF2F8", padding: new Thickness(14, 9, 14, 9));
        titleBar.CornerRadius = new CornerRadius(5, 5, 0, 0);
        return Frame(Stack(titleBar, content), border: LineColor);
    }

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

    public static Button Tool(string label, Icon icon, Action click, string color = Muted)
    {
        var button = Btn("", click, icon, "Flat", color, true);
        button.ToolTip = label;
        button.Padding = new Thickness(6);
        AutomationProperties.SetName(button, label);
        return button;
    }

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

    public static TextBox Input(string value, int length = RotationValidation.NameLength) =>
        new() { Text = value, MaxLength = length, VerticalAlignment = VerticalAlignment.Center };

    public static StackPanel Field(string label, FrameworkElement control)
    {
        AutomationProperties.SetName(control, label);
        return Stack(Txt(label, Muted, 13).Space(bottom: 5), control);
    }

    public static Border Divider() => new() { Height = 1, Background = Paint("#EDF0F5") };
    public static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false,
        PanningMode = PanningMode.VerticalOnly
    };

    public static bool IsUserError(Exception ex) => ex is IOException or InvalidDataException or
        ArgumentException or UnauthorizedAccessException or NotSupportedException;

    public static void Message(Window owner, string text) =>
        MessageBox.Show(owner, text, "Sirus · Демо", MessageBoxButton.OK, MessageBoxImage.Warning);
}
