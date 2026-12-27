using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Sirus.Rotations;

public sealed class RotationStore(string directory)
{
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

    public string PrepareExchangeDirectory()
    {
        string path = Path.Combine(Path.GetDirectoryName(_path)!, "Exchange");
        Directory.CreateDirectory(path);
        return path;
    }

    public static string FileNameFor(Rotation rotation)
    {
        var forbidden = Path.GetInvalidFileNameChars();
        var name = new string(rotation.Name.Select(c => forbidden.Contains(c) ? '_' : c).ToArray());
        return $"Sirus - {name}.rotation.json";
    }

    public Library Load(string defaultCharacter)
    {
        byte[]? bytes = ReadLibrary();
        var library = bytes is null ? Library.Start(defaultCharacter) : Decode<Library>(bytes);
        RotationValidation.Check(library);
        _last = bytes;
        return library;
    }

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

    public void Export(string destination, Rotation rotation, bool overwrite = false)
    {
        RotationValidation.Check(rotation);
        string path = Path.GetFullPath(destination);
        if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Для экспорта выберите файл вне библиотеки ротаций.");
        Write(path, Encode(new Transfer(1, rotation), MaxTransfer), overwrite);
    }

    public static Rotation Import(string source)
    {
        Transfer file = Decode<Transfer>(Read(source, MaxTransfer));
        if (file.Version != 1)
            throw new InvalidDataException("Эта версия файла ротации не поддерживается.");
        RotationValidation.Check(file.Rotation);
        return file.Rotation;
    }

    private byte[]? ReadLibrary()
    {
        try { return Read(_path, MaxLibrary); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private static T Decode<T>(byte[] bytes) where T : class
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
            throw new InvalidDataException("Не удалось прочитать файл ротаций. Проверьте формат и версию.", ex);
        }
    }

    private static byte[] Read(string path, int limit)
    {
        using var file = File.OpenRead(path);
        CheckLength(file.Length, limit);
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static byte[] Encode<T>(T value, int limit)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value, Format);
        CheckLength(bytes.Length, limit);
        return bytes;
    }

    private static void CheckLength(long length, int limit)
    {
        if (length > limit)
            throw new InvalidDataException($"Файл ротаций превышает {limit / (1024 * 1024)} МБ.");
    }

    private static void Write(string path, byte[] bytes, bool overwrite)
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
