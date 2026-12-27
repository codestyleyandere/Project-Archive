using System.Text.Json;
using Sirus.Core.Logic.Pve;

namespace Sirus.Core.Host;

public sealed class PveStore(string directory)
{
    private sealed record Catalog(int Version, List<PveProfile> Profiles);
    private const string Invalid = "Не удалось прочитать pve.json. Проверьте формат и версию. Файл оставлен без изменений.";
    public string FilePath { get; } = Path.Combine(Path.GetFullPath(directory), "pve.json");
    private byte[]? _snapshot;
    private List<PveProfile>? _profiles;

    public PveProfile Load(string character, string spec, string? defaultRotation)
    {
        if (_profiles == null)
        {
            _snapshot = Read();
            _profiles = Decode(_snapshot);
        }
        return _profiles.FirstOrDefault(p => Matches(p, character, spec)) ?? new(character, spec, defaultRotation);
    }

    public void Save(PveProfile profile)
    {
        profile.Check();
        if (_profiles == null)
            Load(profile.Character, profile.Spec, profile.Rotation);
        var entries = new List<PveProfile>(_profiles!);
        int index = entries.FindIndex(p => Matches(p, profile.Character, profile.Spec));
        if (index >= 0)
            entries[index] = profile;
        else
            entries.Add(profile);
        if (entries.Count > 128)
            throw new InvalidDataException("В профилях PvE уже 128 специализаций.");
        var catalog = new Catalog(1, entries);
        var next = JsonSerializer.SerializeToUtf8Bytes(catalog, DemoFiles.Json);
        if (next.Length > MaxBytes)
            throw new InvalidDataException("Файл профилей PvE превышает допустимый размер.");
        var current = Read();
        if ((_snapshot == null) != (current == null) || !current.AsSpan().SequenceEqual(_snapshot))
            throw new InvalidDataException("Профили PvE изменились в другом окне. Откройте приложение заново.");
        if (!next.AsSpan().SequenceEqual(current))
            DemoFiles.Save(FilePath, catalog, overwrite: current != null);
        _profiles = entries;
        _snapshot = next;
    }

    public string SaveReport(PveReport report)
    {
        string path = Path.Combine(Path.GetDirectoryName(FilePath)!, "Reports",
            $"pve-{report.Started:yyyyMMdd-HHmmss}-{report.Id:N}.json");
        DemoFiles.Save(path, report, overwrite: false);
        return path;
    }

    private const int MaxBytes = 4 * 1024 * 1024;
    private byte[]? Read()
    {
        try
        {
            using var stream = File.OpenRead(FilePath);
            if (stream.Length > MaxBytes)
                throw new InvalidDataException(Invalid);
            var data = new byte[(int)stream.Length];
            stream.ReadExactly(data);
            return data;
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    private static List<PveProfile> Decode(byte[]? bytes)
    {
        if (bytes == null)
            return [];
        try
        {
            var file = JsonSerializer.Deserialize<Catalog>(bytes, DemoFiles.Json);
            if (file is not { Version: 1, Profiles.Count: <= 128 })
                throw new InvalidDataException(Invalid);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in file.Profiles)
            {
                if (entry == null || !seen.Add(entry.Character + "\n" + entry.Spec))
                    throw new InvalidDataException(Invalid);
                entry.Check();
            }
            return file.Profiles;
        }
        catch (JsonException error) { throw new InvalidDataException(Invalid, error); }
    }

    private static bool Matches(PveProfile p, string character, string spec) =>
        string.Equals(p.Character, character, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(p.Spec, spec, StringComparison.OrdinalIgnoreCase);
}
