using System.Text.Json;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Core.Host;

// Выбор персонажа, номера профиля и флажков профессии. Эти настройки общие для окна и консоли.

/// <summary>Читает и меняет активные параметры трёх базовых профессий, общие для консоли и окна.</summary>
public sealed class ProfileStore(string directory)
{
    /// <summary>Текущий персонаж задаётся именем, а не положением в списке.</summary>
    private sealed record Catalog(int Version, string Current, List<CharacterProfiles> Characters);

    private const string DefaultName = "Альдор";
    private const string InvalidFile = "Файл profiles.json повреждён или имеет неизвестный формат. Файл сохранён без изменений.";
    private readonly string _path = Path.Combine(Path.GetFullPath(directory), "profiles.json");

    /// <summary>Читает выбранного персонажа. Отсутствующий файл не создаётся до первого изменения.</summary>
    public CharacterProfiles Current()
    {
        Catalog catalog = Read();
        return catalog.Characters.Single(c => c.Name == catalog.Current);
    }

    /// <summary>Выбирает или создаёт персонажа, при необходимости меняет место и один флажок одной профессии.</summary>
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

    /// <summary>
    /// Применяет номер места и все флажки за одну запись. Соседние профессии берём с диска.
    /// Если в другом окне сменился персонаж или его настройки, требуем обновить окно.
    /// </summary>
    public CharacterProfiles Apply(CharacterProfiles expected, Profession job, ProfileChoice choice)
    {
        if (!Enum.IsDefined(job) || choice is not { Number: 1 or 2 })
            throw new InvalidDataException("Проверьте место и настройки профессии.");
        var catalog = Read();
        int index = catalog.Characters.FindIndex(c => c.Name == catalog.Current);
        var current = catalog.Characters[index];
        if (current.Name != expected.Name || current.Get(job) != expected.Get(job))
            throw new InvalidDataException("Настройки профессии уже изменены. Откройте программу заново.");
        var next = current.With(job, choice);
        catalog.Characters[index] = next;
        DemoFiles.Save(_path, catalog, overwrite: true);
        return next;
    }

    // Не допускаем невидимые различия по крайним пробелам и управляющим знакам.
    private static bool ValidName(string? name) => name is { Length: >= 1 and <= 64 } &&
        name.Trim() == name && !name.Any(char.IsControl);

    // Проверяем все записи, включая невыбранные, чтобы следующая запись не скрыла повреждение.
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
