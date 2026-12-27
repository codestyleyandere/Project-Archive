global using System.Windows;
global using System.Windows.Automation;
global using System.Windows.Controls;
global using System.Windows.Controls.Primitives;
global using System.Windows.Media;
global using System.IO;
global using Sirus.Rotations;
global using Xunit;
global using static Sirus.Desktop.Tests.ScreenTest;
using System.Runtime.ExceptionServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Sirus.Desktop.Tests;

internal static class ScreenTest
{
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

    public static Dashboard Open(string home, int width = 860, int height = 634)
    {
        var screen = new Dashboard(home, new RotationStore(home));
        Layout(screen, width, height);
        return screen;
    }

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

    public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T typed)
            yield return typed;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var match in All<T>(VisualTreeHelper.GetChild(root, i)))
                yield return match;
    }

    public static T Find<T>(this FrameworkElement root, string id) where T : FrameworkElement =>
        Assert.Single(All<T>(root), element => AutomationProperties.GetAutomationId(element) == id);

    public static void Press(this FrameworkElement root, string id)
    {
        var button = root.Find<ButtonBase>(id);
        Assert.True(button.IsEnabled);
        if (button is CheckBox box)
            box.IsChecked = !box.IsChecked;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(root);
    }

    public static void Choose(this FrameworkElement root, string id, int index)
    {
        root.Find<ComboBox>(id).SelectedIndex = index;
        Layout(root);
    }

    public static void Capture(this FrameworkElement root, string page)
    {
        string? path = Environment.GetEnvironmentVariable("SIRUS_UI_SNAPSHOTS");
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
