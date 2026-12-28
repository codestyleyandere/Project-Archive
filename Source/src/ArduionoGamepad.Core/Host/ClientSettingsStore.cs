using System.Text.Json;

namespace ArduionoGamepad.Core.Host;

// В client.json храним только папку и вид журнала. Перезапись разрешена, пока файл совпадает с прочитанной версией.

/// <summary>Выбранная локальная папка и тип журнала без содержимого файлов.</summary>
public sealed record ClientSettings(string Folder, ClientLogKind Journal);

/// <summary>Хранит выбор страницы «Клиент» отдельно от профилей занятий и данных персонажа.</summary>
public sealed class ClientSettingsStore(string directory)
{
    /// <summary>Версия формата позволяет отклонять неизвестные варианты при чтении.</summary>
    private sealed record Document(int Version, ClientSettings Settings);
    private const string Invalid = "Не удалось прочитать client.json. Настройки сохранены без изменений.";
    /// <summary>Расположение настроек наблюдения в каталоге данных.</summary>
    public string FilePath { get; } = Path.Combine(Path.GetFullPath(directory), "client.json");
    private byte[]? _snapshot;
    private bool _loaded;

    /// <summary>Возвращает пустой выбор при первом запуске. Повреждённый файл остаётся без изменений.</summary>
    public ClientSettings? Load()
    {
        _loaded = false;
        var bytes = Read();
        ClientSettings? result = null;
        if (bytes != null)
        {
            try
            {
                var document = JsonSerializer.Deserialize<Document>(bytes, DemoFiles.Json);
                if (document is not { Version: 1, Settings: { } saved })
                    throw new InvalidDataException(Invalid);
                result = Validate(saved);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidDataException)
            {
                throw new InvalidDataException(Invalid, ex);
            }
        }
        _snapshot = bytes;
        _loaded = true;
        return result;
    }

    /// <summary>Сверяет прочитанную версию перед заменой файла и избегает повторной записи идентичных данных.</summary>
    public void Save(ClientSettings settings)
    {
        var document = new Document(1, Validate(settings));
        if (!_loaded)
            Load();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, DemoFiles.Json);
        if (bytes.Length > MaxBytes)
            throw new InvalidDataException("Слишком длинный путь к клиенту.");
        var current = Read();
        if ((_snapshot == null) != (current == null) || !current.AsSpan().SequenceEqual(_snapshot))
            throw new InvalidDataException("Настройки клиента изменились. Откройте приложение заново.");
        if (!bytes.AsSpan().SequenceEqual(current))
            DemoFiles.Save(FilePath, document, overwrite: current != null);
        _snapshot = bytes;
    }

    // Нормализуем путь только после проверки выбранного вида журнала.
    private static ClientSettings Validate(ClientSettings settings)
    {
        if (!Enum.IsDefined(settings.Journal))
            throw new InvalidDataException(Invalid);
        return settings with { Folder = ClientInstallation.LocalFolder(settings.Folder) };
    }

    private const int MaxBytes = 16 * 1024;
    // До выделения памяти ограничиваем размер. Отсутствие файла отличается от ошибки доступа.
    private byte[]? Read()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            if (stream.Length > MaxBytes)
                throw new InvalidDataException(Invalid);
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }
}
