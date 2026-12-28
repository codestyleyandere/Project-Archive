using ArduionoGamepad.Core.Host;
using System.Reflection;

namespace ArduionoGamepad.Desktop.Tests;

/// <summary>Первый запуск, проверка распакованной сборки и единые подписи продукта.</summary>
public class ApplicationTests
{
    /// <summary>Создание компоновки для проверки не открывает окно и не записывает файл пользователя.</summary>
    [Fact]
    public void ReleaseCheckBuildsARealLayoutWithoutOpeningWindowsOrWritingUserSettings() => Run(home =>
    {
        var data = Path.Combine(home, "Data");
        int searches = 0;
        var client = new ClientObserver(new ClientSettingsStore(data), () =>
        {
            searches++;
            return null;
        });
        var screen = new Dashboard(data, new RotationStore(data), client: client);
        Assert.True(App.CheckLayout(screen));
        Assert.Equal(640, screen.ActualWidth);
        Assert.False(screen.IsLoaded);
        Assert.Null(Window.GetWindow(screen));
        Assert.Equal(0, searches);
        Assert.False(Directory.Exists(data));
    });

    /// <summary>
    /// Сверяем название сборок и экспортируемого файла на всех страницах, включая включённый вручную симулятор.
    /// </summary>
    [Fact]
    public void ProductNameIsConsistentAcrossWindowsAndRotationExports() => Run(home =>
    {
        const string product = "ArduionoGamepad";
        var application = typeof(Dashboard).Assembly;
        Assert.Equal(product, application.GetName().Name);
        Assert.Equal(product, application.GetCustomAttribute<AssemblyProductAttribute>()!.Product);
        Assert.Equal(product + ".Core", typeof(PvpStore).Assembly.GetName().Name);
        Assert.Equal(product + ".Rotations", typeof(Rotation).Assembly.GetName().Name);
        Assert.StartsWith(product + " - ", RotationStore.FileNameFor(Rotation.Example));
        var screen = OpenWithSimulator(home, 640, 885);
        foreach (var section in Enum.GetValues<Section>())
        {
            screen.Press("tab." + section);
            Assert.Contains(All<TextBlock>(screen), text => text.Text.StartsWith(product, StringComparison.Ordinal));
            Assert.Contains(All<TextBlock>(screen), text => text.Text ==
                (section == Section.Client ? "Только чтение" : "Демо"));
        }
    });

    /// <summary>Предложение папки появляется по запросу и не зависит от имени родительской директории.</summary>
    [Fact]
    public void SuggestionIsLazyAndDoesNotDependOnTheNameOfTheGameFolder() => Run(home =>
    {
        string first = Path.Combine(home, "Моя игра");
        string second = Path.Combine(home, "Ещё одна игра");
        var store = new ClientSettingsStore(Path.Combine(home, "Data"));
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(Path.Combine(first, "Вложенная"));
        int calls = 0;
        ClientInstallation? Inspect(string path)
        {
            calls++;
            return path == first || path == second ? new(path, "WoW.exe", "5.4.8") : null;
        }
        var observer = new ClientObserver(store, () => ClientObserver.FindInstallation(home, Inspect));
        var screen = new Dashboard(home, new RotationStore(home), client: observer);
        Layout(screen, 860, 860);
        Assert.Equal(0, calls);
        screen.Press("tab.Client");
        Assert.Equal(first, observer.Folder);
        Assert.Null(observer.CheckedAt);
        Assert.False(File.Exists(store.FilePath));
        Directory.CreateDirectory(second);
        Assert.Null(ClientObserver.FindInstallation(home, Inspect));
        store.Save(new(second, ClientLogKind.Combat));
        var restored = new ClientObserver(store, () => throw new InvalidOperationException("Задана своя папка"));
        restored.Load();
        Assert.Equal(second, restored.Folder);
        Assert.Equal(ClientLogKind.Combat, restored.Kind);
    });
}
