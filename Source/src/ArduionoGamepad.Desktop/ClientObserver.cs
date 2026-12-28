using System.ComponentModel;
using ArduionoGamepad.Core.Diagnostics;
using System.Runtime.InteropServices;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Desktop;

// Граница локальной диагностики. Поиск установки, проверка окна и журнала выполняются независимо.

internal enum WindowPresence { Unchecked, Missing, Visible, Minimized }

/// <summary>Проверка наличия и видимости окна по заголовку средствами Windows, без управления этим окном.</summary>
internal static class ClientWindow
{
    // По заголовку можно найти окно. Имя игрока и состояние входа в мир из него неизвестны.
    /// <summary>Различает отсутствие, свёрнутое состояние и видимое окно. Не подтверждает игровой сеанс.</summary>
    public static WindowPresence Detect(string title)
    {
        nint window = FindWindowW(null, title);
        if (window == 0 || !IsWindowVisible(window)) return WindowPresence.Missing;
        return IsIconic(window) ? WindowPresence.Minimized : WindowPresence.Visible;
    }

    // Системная проверка совпадения заголовка окна.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowW(string? className, string title);

    // Сведения о видимости для подписи на диагностической странице.
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsWindowVisible(nint window);

    // Сведения о свёрнутом состоянии окна без изменения его положения.
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsIconic(nint window);
}

/// <summary>Собирает независимые результаты проверки установки, окна и локального журнала.</summary>
internal sealed class ClientObserver(ClientSettingsStore store, Func<string?>? suggestion = null,
    Func<WindowPresence>? detect = null, Func<string, ClientInstallation?>? inspect = null,
    ClientProfile? profile = null, string? profileWarning = null)
{
    /// <summary>Действующая конфигурация названий файлов и ожидаемой версии.</summary>
    public ClientProfile Profile { get; } = profile ?? ClientProfile.Default;
    /// <summary>Пояснение при невозможности загрузить пользовательскую конфигурацию.</summary>
    public string? ProfileWarning { get; } = profileWarning;
    /// <summary>Путь к сохранённому выбору папки и вида журнала.</summary>
    public string SettingsFile => store.FilePath;

    // Одна точка подключения профиля. Ошибка настройки диагностики не блокирует остальные разделы.
    /// <summary>Читает конфигурацию. Поиск возможной папки откладывается до открытия соответствующей страницы.</summary>
    public static ClientObserver Create(string data, string config, string? searchRoot)
    {
        ClientProfile selected;
        string? warning = null;
        try { selected = ClientProfile.Load(config); }
        catch (Exception error) when (IsUserError(error))
        {
            selected = ClientProfile.Default;
            warning = $"Ошибка в {ClientProfile.FileName}. {error.Message} Используется встроенный профиль.";
        }
        string? Suggest() => searchRoot == null ? null :
            FindInstallation(searchRoot, folder => ClientInstallation.Inspect(folder, selected));
        return new(new ClientSettingsStore(data), Suggest, profile: selected, profileWarning: warning);
    }
    /// <summary>Выбор пользователя либо локальное предложение до подтверждения.</summary>
    public string? Folder { get; private set; }
    /// <summary>Выбранный источник строк для проверки.</summary>
    public ClientLogKind Kind { get; private set; }
    /// <summary>Результат последней проверки файла установки.</summary>
    public ClientInstallation? Installation { get; private set; }
    /// <summary>Видимость на момент проверки, отдельно от сведений из журнала.</summary>
    public WindowPresence Window { get; private set; }
    /// <summary>Локальное время последней выполненной проверки.</summary>
    public DateTime? CheckedAt { get; private set; }
    /// <summary>Текущий источник строк. Меняется при смене папки или вида журнала.</summary>
    public ClientLog? Log { get; private set; }
    /// <summary>Предупреждение, не препятствующее показу прочитанных сведений.</summary>
    public string? Warning { get; private set; }
    /// <summary>Пояснение ошибки, если последняя операция не выполнена.</summary>
    public string? Error { get; private set; }

    // Проверяем папку и один уровень вложенности. Если есть две установки, выбирает пользователь.
    internal static string? FindInstallation(string parent, Func<string, ClientInstallation?>? identify = null)
    {
        try
        {
            if (!Directory.Exists(parent) || File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint))
                return null;
            identify ??= ClientInstallation.Inspect;
            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            var folders = Directory.EnumerateDirectories(parent, "*", options).Prepend(parent);
            string? match = null;
            foreach (string folder in folders)
            {
                if (identify(folder) == null) continue;
                if (match != null) return null;
                match = folder;
            }
            return match;
        }
        catch (Exception error) when (IsUserError(error) || error is Win32Exception) { return null; }
    }

    /// <summary>Восстанавливает только выбор пользователя. Чтение журнала начнётся после его команды.</summary>
    public void Load()
    {
        try
        {
            if (store.Load() is { } saved)
            {
                Folder = saved.Folder;
                Kind = saved.Journal;
            }
            else
                Folder = suggestion?.Invoke();
        }
        catch (Exception error) when (IsUserError(error))
        {
            Warning = "Настройки клиента недоступны. Текущий выбор действует до закрытия окна.";
        }
    }

    /// <summary>При смене папки или типа сбрасывает старые события и время последней проверки.</summary>
    public void Select(string? folder, ClientLogKind kind)
    {
        if (folder == Folder && kind == Kind)
            return;
        Log = null;
        CheckedAt = null;
        Window = WindowPresence.Unchecked;
        Installation = null;
        Error = null;
        Kind = kind;
        Folder = folder;
        if (folder == null) return;
        try
        {
            store.Save(new(folder, kind));
            Warning = null;
        }
        catch (Exception error) when (IsUserError(error))
        {
            Warning = "Не удалось сохранить client.json. Текущий выбор действует до закрытия окна.";
        }
    }

    /// <summary>Проверяет окно независимо от папки, затем читает свойства файла и пополнение журнала.</summary>
    public void Check()
    {
        Error = null;
        Installation = null;
        CheckedAt = DateTime.Now;
        Window = detect != null ? detect() : ClientWindow.Detect(Profile.WindowTitle);
        if (Folder == null) return;
        try
        {
            Installation = inspect != null ? inspect(Folder) : ClientInstallation.Inspect(Folder, Profile);
            Log ??= new ClientLog(Folder, Kind, Profile);
            Log.Poll();
        }
        catch (Exception error) when (IsUserError(error) || error is Win32Exception)
        {
            Log = null;
            Error = "Не удалось проверить папку. Выберите доступный локальный каталог игры.";
        }
    }
}
