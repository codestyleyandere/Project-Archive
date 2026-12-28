using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Logic.Pvp;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Desktop;

/// <summary>
/// Реестр разделов окна №11. Ключ сохраняется на диске и не зависит от перевода.
/// Эти же элементы формируют меню, справку и списки общих настроек.
/// </summary>
internal static class ModuleCatalog
{
    /// <summary>Одна запись одновременно задаёт ключ хранения, подпись, значок и подсказку в справке.</summary>
    internal sealed record Page(Section Section, string Key, string Caption, Icon Image, string Help);

    // «Настройки» в заголовке всегда доступны, поэтому в список отключаемых разделов не входят.
    internal static readonly Page[] Pages =
    [
        new(Section.Overview, "Professions", "Профессии", Icon.Bag, "Выберите занятие и профиль. Шкуры и ткань имеют отдельные маршруты."),
        new(Section.Rotations, "Rotations", "Ротации", Icon.Rotation, "Добавьте способность. Для поединка задайте эффект в демо и урон."),
        new(Section.Simulator, "Simulator", "Симулятор", Icon.Trial, "Задайте состояние и нажмите «Сравнить». Закрепите А до правок и сохраните шаг."),
        new(Section.Pve, "Pve", "PvE", Icon.Target, "Выберите режим фарма. В маршрутах используйте «Новый» для записи точек на схеме."),
        new(Section.Pvp, "Pvp", "PvP", Icon.Swords, "В матче сравните, кого выбрали соперники и кто получил урон."),
        new(Section.Client, "Client", "Клиент", Icon.Display, "Проверьте установку и журналы или откройте снимок из /agp на странице «Персонаж»."),
        new(Section.Style, "Style", "Справка", Icon.Help, "Памятка и быстрый переход к доступным разделам.")
    ];

    /// <summary>Карточка занятия связана либо с базовой профессией, либо с учебным режимом PvE.</summary>
    internal sealed record Job(string Id, string Name, Icon Image, string Color, string Tint,
        Profession? Basic = null, PveMode? Craft = null)
    {
        /// <summary>Префикс отделяет карточку от раздела с похожим названием.</summary>
        public string Key => "Job." + Id;
    }

    // Три прежних занятия живут в общих с консолью профилях. Три новых используют PveSession.
    internal static readonly Job[] Jobs =
    [
        new("Mining", "Горное дело", Icon.Mining, "#97551E", "#FAEAD8", Profession.Mining),
        new("Herbalism", "Травничество", Icon.Herbalism, "#26754A", "#DFF2E5", Profession.Herbalism),
        new("Fishing", "Рыбалка", Icon.Fishing, "#156695", "#DCEEFA", Profession.Fishing),
        new("Skin", "Снятие шкур", Icon.Skin, "#9A4E37", "#FAE5DB", Craft: PveMode.Skin),
        new("ClothRoute", "Портняжное дело", Icon.Tailor, "#976023", "#FAEDD7", Craft: PveMode.ClothRoute),
        new("Disenchant", "Распыление", Icon.Disenchant, "#7347A3", "#EEE5FA", Craft: PveMode.Disenchant)
    ];

    internal static readonly (PveMode Mode, string Name)[] Combat =
    [
        (PveMode.Hunt, "Фарм выбранных мобов"),
        (PveMode.MobRoute, "Фарм мобов по маршруту"),
        (PveMode.DungeonRoute, "Фарм подземелий по маршруту"),
        (PveMode.Quest, "Прокачка на квестах"),
        (PveMode.Queue, "Подземелья · только очередь"),
        (PveMode.Dungeon, "Подземелья · с группой"),
        (PveMode.Leveling, "Прокачка до 40-го уровня")
    ];

    internal static readonly (PvpMode Mode, string Name)[] Matches =
    [
        (PvpMode.Coach, "Помощник на поле боя"),
        (PvpMode.Series, "Серия полей боя"),
        (PvpMode.Arena, "Арена")
    ];

    /// <summary>Оба способа снятия шкур включаются и отключаются одной карточкой.</summary>
    internal static Job? ForCraft(PveMode mode) => Jobs.FirstOrDefault(job =>
        job.Craft == (mode == PveMode.SkinRoute ? PveMode.Skin : mode));

    // Формируем ключ настройки боевого режима без зависимости от его перевода.
    internal static string ForCombat(PveMode mode) => "PvE." + mode;
    // У каждого режима матчей свой ключ внутри раздела PvP.
    internal static string ForMatch(PvpMode mode) => "PvP." + mode;
}

/// <summary>Настройки окна не принадлежат игровому персонажу. Пустой список означает «показать всё».</summary>
internal sealed record ModuleOptions(int Version, string[] Disabled)
{
    // Показывает все занятия и скрывает только симулятор при первом запуске.
    internal static ModuleOptions Defaults => new(1, ["Simulator"]);

    // Проверяем структуру перед применением настроек и не портим данные от других версий.
    internal static void Check(ModuleOptions value)
    {
        // Ключи удалённых модулей оставляем на диске. Они не ломают запуск обновлённой версии.
        if (value.Version != 1 || value.Disabled == null || value.Disabled.Length > 256 ||
            value.Disabled.Any(key => string.IsNullOrWhiteSpace(key) || key.Length > 100 || key.Any(char.IsControl)))
            throw new InvalidDataException("Не удалось прочесть modules.json. Проверьте формат и версию.");
    }
}
