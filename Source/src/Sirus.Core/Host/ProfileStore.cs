using System.Text.Json;
using Sirus.Core.Model;

namespace Sirus.Core.Host;

public sealed class ProfileStore(string directory)
{
    private sealed record Catalog(int Version, string Current, List<CharacterProfiles> Characters);

    private const string DefaultName = "Альдор";
    private const string InvalidFile = "Файл profiles.json повреждён или имеет неизвестный формат. Файл сохранён без изменений.";
    private readonly string _path = Path.Combine(Path.GetFullPath(directory), "profiles.json");

    public CharacterProfiles Current()
    {
        Catalog catalog = Read();
        return catalog.Characters.Single(c => c.Name == catalog.Current);
    }

    public CharacterProfiles Change(string? character = null, Profession? profession = null,
        int? profile = null, int? toggle = null)
    {
        if (profile is < 1 or > 2 || toggle is < 1 or > 4)
            throw new ArgumentException("Профиль должен быть 1 или 2, флажок — от 1 до 4.");
        if (profession is null && (profile.HasValue || toggle.HasValue))
            throw new ArgumentException("Выберите профессию для изменения настроек.");

        var catalog = Read();
        string name = character?.Trim().Normalize() ?? catalog.Current;
        if (!ValidName(name))
            throw new ArgumentException("Укажите имя персонажа длиной от 1 до 64 символов без управляющих знаков.");

        int index = catalog.Characters.FindIndex(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
        var selected = index < 0 ? CharacterProfiles.Create(name) : catalog.Characters[index];
        if (profession.HasValue)
        {
            ProfileChoice choice = selected.Get(profession.Value);
            if (profile.HasValue)
                choice = choice with { Number = profile.Value };
            if (toggle.HasValue)
                choice = choice.Toggle(toggle.Value);
            selected = selected.With(profession.Value, choice);
        }

        if (index < 0)
            catalog.Characters.Add(selected);
        else
            catalog.Characters[index] = selected;
        DemoFiles.Save(_path, catalog with { Current = selected.Name }, overwrite: true);
        return selected;
    }

    private static bool ValidName(string? name) => name is { Length: >= 1 and <= 64 } &&
        name.Trim() == name && !name.Any(char.IsControl);

    private Catalog Read()
    {
        try
        {
            using var file = File.OpenRead(_path);
            Catalog? catalog = JsonSerializer.Deserialize<Catalog>(file, DemoFiles.Json);
            if (catalog is not { Version: 1, Characters.Count: > 0 })
                throw new InvalidDataException(InvalidFile);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var character in catalog.Characters)
            {
                if (character is null || !ValidName(character.Name) || !names.Add(character.Name) ||
                    Enum.GetValues<Profession>().Any(job => character.Get(job) is not { Number: 1 or 2 }))
                    throw new InvalidDataException(InvalidFile);
            }
            if (!catalog.Characters.Any(c => c.Name == catalog.Current))
                throw new InvalidDataException(InvalidFile);
            return catalog;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new Catalog(1, DefaultName, [CharacterProfiles.Create(DefaultName)]);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(InvalidFile, error);
        }
    }
}
