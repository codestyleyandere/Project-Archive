global using System.Windows;
global using System.Windows.Automation;
global using System.Windows.Controls;
global using System.Windows.Controls.Primitives;
global using System.Windows.Media;
global using System.IO;
global using ArduionoGamepad.Rotations;
global using Xunit;
global using static ArduionoGamepad.Desktop.Tests.ScreenTest;
using ArduionoGamepad.Core.Logic.Pve;
using System.Runtime.ExceptionServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Общая среда проверки WPF без доступа к данным установленной программы.</summary>
internal static class ScreenTest
{
    /// <summary>Изолирует сценарий в отдельном потоке STA и удаляет только его временную папку в конце.</summary>
    public static void Run(Action<string> test)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            string home = Path.Combine(AppContext.BaseDirectory, $"ui-{Guid.NewGuid():N}");
            try { test(home); }
            catch (Exception ex) { error = ex; }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                if (Directory.Exists(home))
                    Directory.Delete(home, recursive: true);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "Тайм-аут проверки WPF.");
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>Загружает главное содержимое с заданными размерами без системного окна.</summary>
    public static Dashboard Open(string home, int width = 860, int height = 634)
    {
        var screen = new Dashboard(home, new RotationStore(home));
        Layout(screen, width, height);
        return screen;
    }

    /// <summary>Симулятор включается тем же флажком, что и у пользователя, без подготовки JSON.</summary>
    public static Dashboard OpenWithSimulator(string home, int width = 860, int height = 634)
    {
        var screen = Open(home, width, height);
        screen.Press("tab.Modules");
        if (screen.Find<CheckBox>("module.Simulator").IsChecked != true)
            screen.Press("module.Simulator");
        screen.Press("tab.Professions");
        return screen;
    }

    /// <summary>Выполняет измерение и размещение с обработкой отложенных вызовов диспетчера.</summary>
    public static void Layout(FrameworkElement root, double width = 0, double height = 0)
    {
        var size = new Size(width == 0 ? root.ActualWidth : width, height == 0 ? root.ActualHeight : height);
        for (int i = 0; i < 2; i++)
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
        }
    }

    /// <summary>Перечисляет элементы визуального дерева нужного типа, включая вложенные шаблоны.</summary>
    public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T typed)
            yield return typed;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var match in All<T>(VisualTreeHelper.GetChild(root, i)))
                yield return match;
    }

    /// <summary>Требует ровно один элемент со стабильным идентификатором, независимо от языка подписи.</summary>
    public static T Find<T>(this FrameworkElement root, string id) where T : FrameworkElement =>
        Assert.Single(All<T>(root), element => AutomationProperties.GetAutomationId(element) == id);

    /// <summary>Проверяет доступность, имитирует нажатие и дожидается обновления компоновки.</summary>
    public static void Press(this FrameworkElement root, string id)
    {
        var button = root.Find<ButtonBase>(id);
        Assert.True(button.IsEnabled);
        if (button is CheckBox box)
            box.IsChecked = !box.IsChecked;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(root);
    }

    /// <summary>Меняет выбранный пункт списка и доводит обновление формы до конца.</summary>
    public static void Choose(this FrameworkElement root, string id, int index)
    {
        root.Find<ComboBox>(id).SelectedIndex = index;
        Layout(root);
    }

    // Проверяем реальные названия режимов и используем их вместо чисел из формата хранения.
    /// <summary>Ищет режим по подписи среди доступных элементов, не полагаясь на порядок перечисления.</summary>
    public static void ChooseCombat(this FrameworkElement root, PveMode mode)
    {
        var choice = root.Find<ComboBox>("pve.mode");
        string title = ModuleCatalog.Combat.Single(entry => entry.Mode == mode).Name;
        int index = choice.Items.IndexOf(title);
        Assert.True(index >= 0, title);
        root.Choose("pve.mode", index);
        Assert.Equal(title, root.Find<ComboBox>("pve.mode").SelectedItem);
    }

    /// <summary>Сохраняет снимок WPF только при явно заданной папке контрольных изображений.</summary>
    public static void Capture(this FrameworkElement root, string page)
    {
        string? path = Environment.GetEnvironmentVariable("ARDUIONOGAMEPAD_UI_SNAPSHOTS");
        if (string.IsNullOrWhiteSpace(path))
            return;
        Directory.CreateDirectory(path);
        int width = (int)root.ActualWidth;
        var bitmap = new RenderTargetBitmap(width, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(path, $"{page}-{width}.png"));
        encoder.Save(stream);
    }
}
