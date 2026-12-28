using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Rotations;

/// <summary>Набор ручных состояний и необязательная копия ротации до изменений.</summary>
public sealed record ComparisonSet(ImmutableArray<CombatSample> Samples, Rotation? Baseline = null)
{
    /// <summary>Максимум ручных состояний на одну специализацию.</summary>
    public const int Limit = 16;
    /// <summary>Исходный набор без шагов и закреплённой версии.</summary>
    public static ComparisonSet Empty => new([]);

    /// <summary>Добавляет проверенное состояние в конец, оставляя прежний набор для отмены.</summary>
    public ComparisonSet Append(CombatSample sample)
    {
        if (Samples.Length >= Limit)
            throw new InvalidDataException($"Можно сохранить до {Limit} шагов. Удалите ненужный шаг.");
        sample.Validate();
        return this with { Samples = Samples.Add(sample) };
    }
}

/// <summary>
/// Файл comparisons.json независим от rotations.json. Его читаем только при открытии сравнения.
/// При повреждении данных обычный симулятор и редактор остаются доступны.
/// </summary>
public sealed class ComparisonStore(string directory)
{
    private const int MaxBytes = 16 * 1024 * 1024;
    private const int MaxSignals = RotationValidation.MaxRules * (RotationValidation.MaxNodes + 1);
    private readonly string _path = Path.Combine(Path.GetFullPath(directory), "comparisons.json");
    private byte[]? _last;
    private ImmutableArray<ProfileData> _profiles;

    /// <summary>Версия документа и все сохранённые наборы.</summary>
    private sealed record FileData(int Version, ImmutableArray<ProfileData> Profiles);
    /// <summary>Данные одной пары персонаж и специализация, включая необязательную версию до правок.</summary>
    private sealed record ProfileData(string Character, string Spec, Rotation? Baseline, ImmutableArray<Frame> Samples);
    /// <summary>Отдельная запись эффекта с указанием владельца и признака ослабления.</summary>
    private sealed record Aura([property: JsonRequired] Unit Unit, [property: JsonRequired] bool Debuff,
        string Name, SampleEffect Effect);
    /// <summary>Сериализуемое состояние с явными списками эффектов и недоступных способностей.</summary>
    private sealed record Frame(CombatSample State, ImmutableArray<string> Unavailable, ImmutableArray<Aura> Effects)
    {
        // Разделяем простые поля и коллекции для обратимого обмена с JSON.
        internal static Frame From(CombatSample sample) => new(sample.WithoutSignals(),
            [.. sample.Unavailable.Order(StringComparer.OrdinalIgnoreCase)],
            [.. sample.Effects.OrderBy(x => x.Key.Unit).ThenBy(x => x.Key.Debuff)
                .ThenBy(x => x.Key.Name, StringComparer.Ordinal)
                .Select(x => new Aura(x.Key.Unit, x.Key.Debuff, x.Key.Name, x.Value))]);

        // Восстанавливаем нормализованные ключи эффектов и запрещаем повтор одного и того же сигнала.
        internal CombatSample Restore()
        {
            if (State == null || Unavailable.IsDefault || Effects.IsDefault ||
                Unavailable.Length > MaxSignals || Effects.Length > MaxSignals)
                throw new InvalidDataException("Не удалось прочитать состояние шага.");
            State.Validate();
            // Восстанавливаем через обычные методы модели, чтобы не потерять нормализацию и проверку диапазонов.
            var result = State;
            foreach (var name in Unavailable)
            {
                if (!ValidName(name) || !result.Ready(name))
                    throw new InvalidDataException("Проверьте список недоступных способностей.");
                result = result.WithAbility(name, false);
            }
            foreach (var item in Effects)
            {
                if (item?.Effect == null || !Enum.IsDefined(item.Unit) || !ValidName(item.Name))
                    throw new InvalidDataException("Эффект в сохранённом шаге повреждён.");
                var id = new EffectId(item.Unit, item.Debuff, item.Name);
                if (result.Effect(id) != null)
                    throw new InvalidDataException("Один эффект встречается в шаге дважды.");
                result = result.WithEffect(id, item.Effect);
            }
            return result;
        }
    }

    /// <summary>Возвращает набор текущей специализации и проверяет остальные записи перед следующей записью.</summary>
    public ComparisonSet Load(string character, string spec)
    {
        CheckProfile(character, spec);
        var bytes = Read();
        ImmutableArray<ProfileData> profiles = bytes == null ? [] : RotationStore.Decode<FileData>(bytes, "сравнения") switch
        {
            { Version: 1 } content => content.Profiles,
            _ => throw new InvalidDataException("Неизвестная версия файла сравнения.")
        };
        if (profiles.IsDefault || profiles.Length > RotationValidation.MaxRoles)
            throw new InvalidDataException("Проверьте список профилей сравнения.");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = ComparisonSet.Empty;
        foreach (var item in profiles)
        {
            if (item == null || !keys.Add(item.Character + "\n" + item.Spec))
                throw new InvalidDataException("Профиль сравнения отсутствует или повторяется.");
            CheckProfile(item.Character, item.Spec);
            var steps = Restore(item);
            if (Same(item, character, spec))
                current = steps;
        }
        _profiles = profiles;
        _last = bytes;
        return current;
    }

    /// <summary>Сохраняет только изменяемый набор, проверяя число профилей, длину шагов и правки на диске.</summary>
    public void Save(string character, string spec, ComparisonSet set)
    {
        CheckProfile(character, spec);
        if (_profiles.IsDefault)
            throw new InvalidOperationException("Перед изменением откройте набор сравнения.");
        if (set.Samples.IsDefault || set.Samples.Length > ComparisonSet.Limit || set.Samples.Any(s => s == null))
            throw new InvalidDataException("Проверьте количество и содержимое шагов.");
        var entry = new ProfileData(character, spec, set.Baseline, [.. set.Samples.Select(Frame.From)]);
        Restore(entry);
        var previous = _profiles.FirstOrDefault(item => Same(item, character, spec));
        var profiles = previous == null ? _profiles.Add(entry) : _profiles.Replace(previous, entry);
        if (profiles.Length > RotationValidation.MaxRoles)
            throw new InvalidDataException("Достигнут предел числа профилей.");
        byte[] bytes = RotationStore.Encode(new FileData(1, profiles), MaxBytes);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        using var gate = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        var disk = Read();
        if ((disk is null) != (_last is null) || !disk.AsSpan().SequenceEqual(_last))
            throw new IOException("Набор изменился в другом окне. Откройте сравнение заново.");
        RotationStore.Write(_path, bytes, disk != null);
        _profiles = profiles;
        _last = bytes;
    }

    // Отсутствующий файл означает, что пользователь ещё не записывал сравнения.
    private byte[]? Read()
    {
        try { return RotationStore.Read(_path, MaxBytes); }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    // Проверяем ротацию и каждый шаг перед передачей набора в интерфейс.
    private static ComparisonSet Restore(ProfileData entry)
    {
        if (entry.Baseline != null)
            RotationValidation.Check(entry.Baseline);
        if (entry.Samples.IsDefault || entry.Samples.Length > ComparisonSet.Limit || entry.Samples.Any(s => s == null))
            throw new InvalidDataException("Недопустимый набор шагов сравнения.");
        try { return new([.. entry.Samples.Select(s => s.Restore())], entry.Baseline); }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("В шаге сравнения есть недопустимое значение.", error);
        }
    }

    // Сравниваем пару имён без учёта регистра, как в редакторе.
    private static bool Same(ProfileData profile, string character, string spec) =>
        profile.Character.Equals(character, StringComparison.OrdinalIgnoreCase) &&
        profile.Spec.Equals(spec, StringComparison.OrdinalIgnoreCase);
    // Проверяем длину названий эффектов и способностей из внешнего файла.
    private static bool ValidName(string text) => text is { Length: > 0 and <= RotationValidation.NameLength } &&
        text == text.Trim() && text.IsNormalized() && !text.Any(char.IsControl);

    // Некорректные подписи не должны попасть в ключ набора.
    private static void CheckProfile(string character, string spec)
    {
        if (!ValidName(character) || !ValidName(spec))
            throw new InvalidDataException("Укажите персонажа и специализацию для сравнения.");
    }
}
