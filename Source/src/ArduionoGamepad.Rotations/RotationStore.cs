using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ArduionoGamepad.Rotations;

// Разделяет библиотеку и файл обмена одной ротацией. Внешнее изменение файла не затирается при сохранении.

/// <summary>Локальная библиотека и перенос одной ротации. Общий и переносимый файлы имеют разные ограничения.</summary>
public sealed class RotationStore(string directory)
{
    /// <summary>Пакет версии и одной ротации без имени персонажа и снимков.</summary>
    private sealed record Transfer(int Version, Rotation Rotation);
    private const int MaxTransfer = 4 * 1024 * 1024;
    private const int MaxLibrary = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic,
            UnicodeRanges.GeneralPunctuation, UnicodeRanges.Latin1Supplement),
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private readonly string _path = Path.Combine(Path.GetFullPath(directory), "rotations.json");
    private byte[]? _last;

    /// <summary>Подготавливает каталог, откуда открываются диалоги импорта и экспорта.</summary>
    public string PrepareExchangeDirectory()
    {
        string path = Path.Combine(Path.GetDirectoryName(_path)!, "Exchange");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Создаёт безопасное имя переносимого файла по заголовку ротации.</summary>
    public static string FileNameFor(Rotation rotation)
    {
        var forbidden = Path.GetInvalidFileNameChars();
        var name = new string(rotation.Name.Select(c => forbidden.Contains(c) ? '_' : c).ToArray());
        return $"ArduionoGamepad - {name}.rotation.json";
    }

    /// <summary>Читает сохранённый каталог. Начальный пример создаётся только при отсутствии файла.</summary>
    public Library Load(string defaultCharacter)
    {
        byte[]? bytes = ReadLibrary();
        var library = bytes is null ? Library.Start(defaultCharacter) : Decode<Library>(bytes);
        RotationValidation.Check(library);
        _last = bytes;
        return library;
    }

    /// <summary>Сверяет исходную копию с диском перед атомарной заменой проверенной библиотеки.</summary>
    public void Save(Library library)
    {
        RotationValidation.Check(library);
        byte[] bytes = Encode(library, MaxLibrary);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        using var gate = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        var current = ReadLibrary();
        if ((current is null) != (_last is null) || !current.AsSpan().SequenceEqual(_last))
            throw new IOException("Библиотека изменилась в другом окне. Откройте приложение заново.");
        Write(_path, bytes, current is not null);
        _last = bytes;
    }

    /// <summary>Записывает одну ротацию отдельно и защищает путь действующей библиотеки от перезаписи.</summary>
    public void Export(string destination, Rotation rotation, bool overwrite = false)
    {
        RotationValidation.Check(rotation);
        string path = Path.GetFullPath(destination);
        if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для экспорта выберите файл вне библиотеки ротаций.");
        Write(path, Encode(new Transfer(1, rotation), MaxTransfer), overwrite);
    }

    /// <summary>Проверяет объём, версию и все правила файла до добавления в список.</summary>
    public static Rotation Import(string source)
    {
        Transfer file = Decode<Transfer>(Read(source, MaxTransfer));
        if (file.Version != 1)
            throw new InvalidDataException("Эта версия файла ротации не поддерживается.");
        RotationValidation.Check(file.Rotation);
        return file.Rotation;
    }

    // Первый запуск отличаем от повреждения или недоступности существующего файла.
    private byte[]? ReadLibrary()
    {
        try { return Read(_path, MaxLibrary); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    // Тот же строгий формат и способ записи использует отдельный файл ручных сравнений.
    internal static T Decode<T>(byte[] bytes, string topic = "ротаций") where T : class
    {
        try
        {
            ReadOnlySpan<byte> json = bytes;
            if (json.StartsWith(System.Text.Encoding.UTF8.Preamble))
                json = json[System.Text.Encoding.UTF8.Preamble.Length..];
            return JsonSerializer.Deserialize<T>(json, Format) ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new InvalidDataException($"Не удалось прочитать файл {topic}. Проверьте формат и версию.", ex);
        }
    }

    // Ограничиваем размер до выделения массива байтов.
    internal static byte[] Read(string path, int limit)
    {
        using var file = File.OpenRead(path);
        CheckLength(file.Length, limit);
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    // После сериализации проверяем размер в байтах, в том числе для русских названий.
    internal static byte[] Encode<T>(T value, int limit)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Format);
        CheckLength(bytes.Length, limit);
        return bytes;
    }

    // Ограничение зависит от назначения документа.
    private static void CheckLength(long length, int limit)
    {
        if (length > limit)
            throw new InvalidDataException($"Файл ротаций превышает {limit / (1024 * 1024)} МБ.");
    }

    // Сначала полностью записываем временную копию и удаляем её при ошибке замены.
    internal static void Write(string path, byte[] bytes, bool overwrite)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
