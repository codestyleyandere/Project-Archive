using System.Text.Json;

namespace ArduionoGamepad.Core.Host;

/// <summary>
/// Небольшой локальный каталог с проверкой формата, размера и изменений на диске.
/// Подходит для настроек интерфейса и пользовательских наборов фарма. Запросов к сети нет.
/// </summary>
/// <typeparam name="T">Формат данных одного файла. Владелец определяет правила проверки.</typeparam>
public sealed class LocalCatalog<T>(string path, int maxBytes, Action<T> validate) where T : class
{
    private readonly string _file = Path.GetFullPath(path);
    private byte[]? _snapshot;
    private bool _opened;

    /// <summary>Читает существующий файл либо возвращает начальные данные без создания файла.</summary>
    public T Load(T initial)
    {
        byte[]? bytes = Read();
        var data = bytes == null ? initial : Decode(bytes, validate);
        _snapshot = bytes;
        _opened = true;
        return data;
    }

    /// <summary>Читает отдельный файл обмена. Отсутствие файла при импорте является ошибкой.</summary>
    public T LoadExisting()
    {
        var bytes = Read() ?? throw new FileNotFoundException("Выбранный файл больше не существует.", _file);
        return Decode(bytes, validate);
    }

    /// <summary>Отклоняет запись поверх внешней правки. После ошибки остаётся прежняя версия.</summary>
    public void Save(T value)
    {
        if (!_opened) throw new InvalidOperationException("Сначала прочитайте настройки.");
        validate(value);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, DemoFiles.Json);
        CheckLength(bytes.Length);
        byte[]? current = Read();
        if ((current == null) != (_snapshot == null) || !current.AsSpan().SequenceEqual(_snapshot))
            throw new InvalidDataException($"Файл {Path.GetFileName(_file)} изменён в другом окне. Откройте его заново.");
        if (!bytes.AsSpan().SequenceEqual(current))
            DemoFiles.Save(_file, value, overwrite: current != null);
        _snapshot = bytes;
    }

    // Отбрасываем слишком большой файл и при чтении, и перед записью.
    private void CheckLength(long size)
    {
        if (size > maxBytes)
            throw new InvalidDataException($"Превышен размер файла {Path.GetFileName(_file)}.");
    }

    // Размер проверяем до выделения памяти. Повреждённый файл не заменяется пустой версией.
    private byte[]? Read()
    {
        try
        {
            using var stream = File.OpenRead(_file);
            CheckLength(stream.Length);
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    // Отделяем ошибки формата JSON от проверок владельца каталога, сохраняя исходное исключение.
    private T Decode(byte[] bytes, Action<T> check)
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(bytes, DemoFiles.Json);
            if (value == null) throw new JsonException();
            check(value);
            return value;
        }
        catch (Exception error) when (error is JsonException or NotSupportedException)
        {
            throw new InvalidDataException($"Проверьте формат {Path.GetFileName(_file)}. Файл сохранён без изменений.", error);
        }
    }
}
