using System.Windows.Shell;
using Sirus.Core.Host;

namespace Sirus.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            string root = AppContext.BaseDirectory;
            string host = Path.GetFullPath(Path.Combine(root, "..", "Sirus.Host"));
            string professions = File.Exists(Path.Combine(host, "Sirus.Host.exe")) ? host : root;
            var screen = new Dashboard(Path.Combine(professions, "Data"),
                new RotationStore(Path.Combine(root, "Data")), new PveStore(Path.Combine(root, "Data")));
            var window = new Window
            {
                Title = "Sirus · Профессии, ротации и PvE · Демо",
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.CanResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Paint(CanvasColor),
                Width = Math.Min(860, SystemParameters.WorkArea.Width), MaxWidth = 860, MinWidth = 600,
                Height = Math.Min(634, SystemParameters.WorkArea.Height), MinHeight = 470, Content = screen
            };
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 0, GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(10),
                ResizeBorderThickness = new Thickness(5), UseAeroCaptionButtons = false
            });
            window.Show();
        }
        catch (Exception error) when (IsUserError(error))
        {
            MessageBox.Show(error.Message + "\n\nПроверьте файлы настроек в папках Data. Исходные файлы сохранены.",
                "Sirus · Не удалось открыть профиль", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
        }
    }
}
