using System.Text.Json.Serialization;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Core.Model.Farming;

/// <summary>
/// Внешний профиль одного режима. Например, для ткани достаточно пути и ссылки на ротацию.
/// Все остальные маршруты, отметки заданий и партия вещей остаются у владельца.
/// </summary>
public sealed record PveSetup([property: JsonRequired] PveMode Mode, string? Rotation) : FarmSetup
{
    /// <summary>Настройки охоты или ручного сбора шкур.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HuntPlan? Hunt { get; init; }

    /// <summary>Флажок новой добычи из формы охоты. Списки предметов остаются в распылении.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Fresh { get; init; }

    /// <summary>Включает явное разрешение и запреты. Текущий выбор строк в партии не переносится.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SalvagePlan? Salvage { get; init; }

    /// <summary>Выбор учебной цепочки без отметок о её выполнении.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestPlan? Quest { get; init; }

    /// <summary>Параметры очереди или группового похода.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DungeonPlan? Dungeon { get; init; }

    /// <summary>Выбор занятия во время ожидания группы.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LevelPlan? Leveling { get; init; }

    /// <summary>Снимок выбранного пути вместе с точками, повторами и материалом.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FarmRoute? Route { get; init; }

    /// <inheritdoc/>
    public override string ActivityKey() => "PvE." + Mode;

    /// <summary>Точки после чтения с диска находятся в другом массиве. Сравниваем их по порядку.</summary>
    public override bool Matches(FarmSetup? other)
    {
        if (Route == null || other is not PveSetup { Route: { } path } setup) return base.Matches(other);
        return Route.Points.SequenceEqual(path.Points) &&
            this == (setup with { Route = path with { Points = Route.Points } });
    }

    /// <summary>Берёт из общей модели только параметры открытой формы.</summary>
    public static PveSetup Capture(PveProfile profile)
    {
        profile.Check();
        var setup = new PveSetup(profile.Mode, profile.NeedsRotation ? profile.Rotation : null);
        return profile.Mode switch
        {
            PveMode.Hunt => setup with
            {
                Hunt = profile.Hunt with { SkinGoal = new HuntPlan().SkinGoal, SkinExample = default },
                Fresh = profile.Salvage.Mode == SalvageMode.Fresh
            },
            PveMode.Skin => setup with { Hunt = SkinFields(profile.Hunt, new()) },
            PveMode.Disenchant => setup with { Salvage = profile.Salvage },
            PveMode.Quest => setup with { Quest = profile.Quest },
            PveMode.Queue or PveMode.Dungeon => setup with { Dungeon = profile.Dungeon },
            PveMode.Leveling => setup with { Leveling = profile.Leveling },
            _ when profile.IsRoute => setup with
            {
                Route = profile.Routes.Active ?? throw new InvalidDataException("Сначала создайте маршрут на схеме.")
            },
            _ => throw new InvalidDataException("Этот режим пока не поддерживает профили.")
        };
    }

    // Форма шкур редактирует только эти поля. Не сбрасываем цель охоты и её сценарий.
    private static HuntPlan SkinFields(HuntPlan source, HuntPlan target) => target with
    {
        Zone = source.Zone, Radius = source.Radius, Species = source.Species, Exclude = source.Exclude,
        Minutes = source.Minutes, FreeSlots = source.FreeSlots, Reserve = source.Reserve,
        AllowOther = source.AllowOther, MaxAttempts = source.MaxAttempts, SkinGoal = source.SkinGoal,
        SkinExample = source.SkinExample
    };

    /// <summary>Разрешает ровно один набор параметров. Проверка пути зависит от выбранной профессии.</summary>
    internal override void Check()
    {
        var test = new PveProfile("Профиль", "Проверка", Rotation) { Mode = Mode };
        bool valid = Enum.IsDefined(Mode)
            && (test.NeedsRotation || Rotation == null)
            && (Hunt != null) == (Mode is PveMode.Hunt or PveMode.Skin)
            && Fresh.HasValue == (Mode == PveMode.Hunt)
            && (Salvage != null) == (Mode == PveMode.Disenchant)
            && (Quest != null) == (Mode == PveMode.Quest)
            && (Dungeon != null) == (Mode is PveMode.Queue or PveMode.Dungeon)
            && (Leveling != null) == (Mode == PveMode.Leveling)
            && (Route != null) == test.IsRoute;
        if (!valid) throw new InvalidDataException("Режим и содержимое профиля не совпадают.");
        test = test with
        {
            Hunt = Hunt ?? test.Hunt, Quest = Quest ?? test.Quest, Salvage = Salvage ?? test.Salvage,
            Dungeon = Dungeon ?? test.Dungeon, Leveling = Leveling ?? test.Leveling
        };
        if (Route != null) test = test.WithRoutes(new([Route], 0));
        test.Check();
    }

    /// <summary>
    /// Применяет запись к текущей специализации, сохраняя чужие параметры и списки маршрутов.
    /// Указание названия ротации не создаёт способности и не запускает бой.
    /// </summary>
    public PveProfile Apply(PveProfile target)
    {
        Check();
        target.Check();
        if (target.Mode != Mode)
            throw new InvalidDataException("Выберите тот вид фарма, для которого сохранён профиль.");
        var next = target.NeedsRotation ? target with { Rotation = Rotation } : target;
        next = Mode switch
        {
            PveMode.Hunt => next with
            {
                Hunt = Hunt! with { SkinGoal = target.Hunt.SkinGoal, SkinExample = target.Hunt.SkinExample },
                Salvage = target.Salvage with { Mode = Fresh == true ? SalvageMode.Fresh :
                    target.Salvage.Mode == SalvageMode.Fresh ? SalvageMode.Off : target.Salvage.Mode }
            },
            PveMode.Skin => next with { Hunt = SkinFields(Hunt!, target.Hunt), SkinByRoute = false },
            PveMode.Disenchant => next with { Salvage = Salvage! },
            PveMode.Quest => next with { Quest = Quest! },
            PveMode.Queue => next with { Dungeon = Dungeon! with { RouteExample = target.Dungeon.RouteExample } },
            PveMode.Dungeon => next with { Dungeon = Dungeon! with { QueueExample = target.Dungeon.QueueExample } },
            PveMode.Leveling => next with { Leveling = Leveling! },
            _ when next.IsRoute => AddRoute(next, Route!),
            _ => throw new InvalidDataException("Неизвестный режим профиля.")
        };
        next.Check();
        return next;
    }

    /// <summary>
    /// Если путь совпал, выбираем его. Если совпало только имя, подбираем свободный суффикс.
    /// Повторная загрузка того же профиля не создаёт очередной копии.
    /// </summary>
    private static PveProfile AddRoute(PveProfile target, FarmRoute source)
    {
        if (target.Mode == PveMode.SkinRoute) target = target with { SkinByRoute = true };
        var book = target.Routes;
        string name = source.Name.Trim();
        for (int i = 1; i <= RouteBook.MaxRoutes + 1; i++)
        {
            string candidate = i == 1 ? name : FarmPreset.WithNumber(name, i);
            var existing = book.Items.FirstOrDefault(r =>
                string.Equals(r.Name.Trim(), candidate, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
                return target.WithRoutes(book.Save(source with { Name = candidate }, true, target.Mode == PveMode.DungeonRoute));

            // ImmutableArray сравнивает ссылки. После чтения из JSON сопоставляем сами точки.
            if (existing.Points.SequenceEqual(source.Points) &&
                existing == (source with { Points = existing.Points, Name = existing.Name }))
                return target.WithRoutes(book with { Selected = book.Items.IndexOf(existing) });
        }
        throw new InvalidDataException("В списке маршрутов нет свободного места.");
    }
}
