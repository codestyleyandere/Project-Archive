using System.Windows.Shell;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Desktop;

// Вход в настольное приложение. Здесь выбираются папки данных, создаются хранилища и главное окно.

/// <summary>Точка входа настольного окна и режима проверки распакованной сборки.</summary>
public partial class App : Application
{
    /// <summary>
    /// Выбирает папки данных и создаёт единственный экран. В полной сборке базовые профессии разделяют файл с
    /// консолью.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool selfCheck = e.Args is ["--self-check"];
        try
        {
            string root = AppContext.BaseDirectory;
            string host = Path.GetFullPath(Path.Combine(root, "..", "ArduionoGamepad.Host"));
            string professions = File.Exists(Path.Combine(host, "ArduionoGamepad.Host.exe")) ? host : root;
            string data = Path.Combine(root, "Data");
            string drive = Path.GetPathRoot(root)!;
            string? searchRoot = drive.Length == 3 && new DriveInfo(drive).DriveType == DriveType.Fixed
                ? Path.Combine(drive, "Wow") : null;
            var client = ClientObserver.Create(data, Path.Combine(root, "Config"), searchRoot);
            var screen = new Dashboard(Path.Combine(professions, "Data"),
                new RotationStore(data), new PveStore(data), client);
            if (selfCheck)
            {
                // Собираем тот же экран, что видит пользователь. Окно, таймеры и наблюдение
                // за клиентом для проверки распакованного комплекта не запускаем.
                Shutdown(CheckLayout(screen) ? 0 : 2);
                return;
            }
            var window = new Window
            {
                Title = "ArduionoGamepad · Профессии, ротации, PvE и PvP · Демо",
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
        catch (Exception error) when (selfCheck || IsUserError(error))
        {
            if (selfCheck)
            {
                Console.Error.WriteLine(error.Message);
                Shutdown(1);
                return;
            }
            MessageBox.Show(error.Message + "\n\nПроверьте файлы настроек в папках Data. Исходные файлы сохранены.",
                "ArduionoGamepad · Не удалось открыть профиль", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
        }
    }

    // Проверяем компоновку на опорных размерах без показа окна и запуска пользовательского сеанса.
    internal static bool CheckLayout(Dashboard screen)
    {
        foreach (var size in new[] { new Size(860, 634), new Size(640, 885) })
        {
            screen.Measure(size);
            screen.Arrange(new Rect(size));
            screen.UpdateLayout();
            if (screen.Child is not Grid panel || panel.ActualWidth < size.Width - 4 || panel.ActualHeight < size.Height - 4)
                return false;
        }
        return true;
    }
}
