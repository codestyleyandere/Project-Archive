using System.Text.Json.Serialization;
using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Core.Model.Farming;

/// <summary>
/// Один именованный набор. В файл для обмена попадают только имя и параметры занятия.
/// Персонажа и специализацию выбирают на компьютере, где будут применять настройки.
/// </summary>
public sealed record FarmPreset(string Name, FarmSetup Settings)
{
    /// <summary>Отклоняет пустые и слишком длинные имена до записи в каталог.</summary>
    public static string CleanName(string name)
    {
        string clean = name?.Trim().Normalize() ?? "";
        PveProfile.Text(clean, "Название профиля");
        return clean;
    }

    /// <summary>Проверяет также вложенные параметры, полученные из чужого файла.</summary>
    internal void Check()
    {
        if (Settings == null || Name != CleanName(Name))
            throw new InvalidDataException("Проверьте название и параметры профиля.");
        Settings.Check();
    }

    // Для импорта и копирования маршрута правило одно. Длинное имя сокращаем перед суффиксом.
    internal static string WithNumber(string name, int number)
    {
        string suffix = $" ({number})";
        int length = Math.Min(name.Length, 64 - suffix.Length);
        if (length > 0 && char.IsHighSurrogate(name[length - 1])) length--;
        return name[..length].TrimEnd() + suffix;
    }
}

/// <summary>
/// Разрешены только три семейства настроек. Поле kind в JSON выбирает известный тип.
/// При добавлении нового семейства нужны также валидация и обработчик в окне профилей.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ProfessionSetup), "profession")]
[JsonDerivedType(typeof(PveSetup), "pve")]
[JsonDerivedType(typeof(PvpSetup), "pvp")]
public abstract record FarmSetup
{
    /// <summary>Постоянный ключ вида фарма. Одинаковые имена в разных списках допустимы.</summary>
    public abstract string ActivityKey();

    /// <summary>Выбирает сохранённую копию с текущими параметрами при повторном открытии окна.</summary>
    public virtual bool Matches(FarmSetup? other) => Equals(other);

    /// <summary>Повторяет проверки штатной формы до первой записи на диск.</summary>
    internal abstract void Check();
}

/// <summary>Номер исходного примера и четыре флажка одной из трёх базовых профессий.</summary>
public sealed record ProfessionSetup([property: JsonRequired] Profession Job, ProfileChoice Choice) : FarmSetup
{
    /// <inheritdoc/>
    public override string ActivityKey() => "Job." + Job;

    // Отбрасываем чужой номер места до обращения к файлу активного персонажа.
    internal override void Check()
    {
        if (!Enum.IsDefined(Job) || Choice is not { Number: 1 or 2 })
            throw new InvalidDataException("Проверьте профессию, место и параметры сбора.");
    }
}

/// <summary>Параметры учебного матча. В профиле нет имён участников, счёта или подтверждений приглашений.</summary>
public sealed record PvpSetup([property: JsonRequired] PvpMode Mode, string? Rotation,
    PvpRole Role, BattleMap Map, MatchExample Example, int TeamSize, int Limit, int HonorGoal, bool AutoAccept)
    : FarmSetup
{
    /// <inheritdoc/>
    public override string ActivityKey() => "PvP." + Mode;

    /// <summary>Сохраняет настройки упражнения, оставляя активный матч в окне.</summary>
    public static PvpSetup Capture(PvpProfile source) => new(source.Mode, source.Rotation,
        source.Role, source.Map, source.Example, source.TeamSize, source.Limit, source.HonorGoal, source.AutoAccept);

    // Проверяем диапазоны по правилам формы с техническим владельцем, которого нет в файле обмена.
    internal override void Check() => new PvpProfile("Профиль", "Проверка", Rotation)
    {
        Mode = Mode, Role = Role, Map = Map, Example = Example, TeamSize = TeamSize,
        Limit = Limit, HonorGoal = HonorGoal, AutoAccept = AutoAccept
    }.Check();

    /// <summary>Не переносит размер арены в поле боя или настройки серии в одиночный пример.</summary>
    public PvpProfile Apply(PvpProfile target)
    {
        Check();
        if (target.Mode != Mode)
            throw new InvalidDataException("Откройте соответствующий режим PvP.");
        var next = target with { Role = Role, Rotation = Rotation };
        if (Mode != PvpMode.Arena) next = next with { Map = Map };
        if (Mode != PvpMode.Coach)
            next = next with { Limit = Limit, AutoAccept = AutoAccept, Example = Example };
        if (Mode == PvpMode.Arena) next = next with { TeamSize = TeamSize };
        if (Mode == PvpMode.Series) next = next with { HonorGoal = HonorGoal };
        next.Check();
        return next;
    }
}
