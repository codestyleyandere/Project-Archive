using System.Globalization;

namespace ArduionoGamepad.Desktop;

// Общее окно редактирования. До успешной проверки полей исходные данные остаются прежними.

internal sealed class EditDialog : Window
{
    /// <summary>Держит изменения внутри формы до успешного сохранения. При ошибке оставляет поля для исправления.</summary>
    public EditDialog(Window owner, string title, FrameworkElement form, Action save,
        string accept = "Сохранить", double width = 452, string id = "dialog")
    {
        Title = $"ArduionoGamepad · {title} · Демо";
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MaxHeight = Math.Max(330, SystemParameters.WorkArea.Height - 50);
        Width = Math.Min(width, SystemParameters.WorkArea.Width - 16);
        MinWidth = Math.Min(Width, width > 600 ? 620 : 380);
        MinHeight = 160;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanResize;
        Background = Paint(CanvasColor);
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Resources = new ResourceDictionary { Source = new Uri("/ArduionoGamepad;component/Theme.xaml", UriKind.Relative) };
        var error = Txt("", Red, 13, wrap: true).Id("dialog.error");
        error.Visibility = Visibility.Collapsed;
        var cancel = Btn("Отмена", () => Close()).Id("dialog.cancel");
        cancel.IsCancel = true;
        var ok = Btn(accept, () =>
        {
            try
            {
                save();
                DialogResult = true;
            }
            catch (Exception ex) when (IsUserError(ex))
            {
                error.Visibility = Visibility.Visible;
                error.Text = ex.Message;
            }
        }, style: "Primary").Id("dialog.save");
        ok.IsDefault = true;
        ok.MinWidth = 112;
        var footer = Row((-1, error.Space(right: 10)), (0, cancel.Space(right: 10)), (0, ok));
        var shell = new DockPanel { Background = Paint(CanvasColor) };
        var end = Frame(footer, "#E9EEF5", radius: 0, padding: new Thickness(16, 10, 16, 10));
        end.BorderBrush = Paint(LineColor);
        end.BorderThickness = new Thickness(0, 1, 0, 0);
        DockPanel.SetDock(end, Dock.Bottom);
        shell.Children.Add(end);
        shell.Children.Add(Scroll(form.Space(16, 16, 16, 16)));
        Content = shell.Id(id);
        Loaded += (_, _) => MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    /// <summary>Показывает компактное окно ввода имени с переданным действием подтверждения.</summary>
    public static void NameDialog(Window owner, string title, string name, Action<string> save, string accept)
    {
        var input = Input(name).Id("rotation.name");
        var dialog = new EditDialog(owner, title, Field("Название ротации", input),
            () => save(input.Text.Trim().Normalize()), accept);
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        dialog.ShowDialog();
    }

    /// <summary>
    /// Принимает запятую и точку, проверяет единицы и допустимую точность. При желании выделяет ошибочное поле.
    /// </summary>
    public static decimal Number(TextBox input, Metric metric, decimal minimum = 0, bool focus = true)
    {
        var info = metric.Info();
        if (decimal.TryParse(input.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out decimal value) && info.Valid(value) && value >= minimum)
            return value;

        if (focus)
        {
            input.BringIntoView();
            input.Focus();
            input.SelectAll();
        }
        string format = info.Scale == 1 ? "целое число" : "число с точностью до десятых";
        throw new InvalidDataException($"«{info.Label}» — {format} от {minimum} до {info.Max}{info.Suffix}.");
    }
}
