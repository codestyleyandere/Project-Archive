using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Действие при прибытии в точку учебной схемы. Босс доступен только в подземелье.</summary>
public enum WaypointAction { Travel, Fight, Boss }

/// <summary>Позиция на условной схеме от 0 до 100. Координаты не связаны с картой клиента.</summary>
/// <param name="Label">Название места, которое попадёт в журнал.</param>
/// <param name="X">Положение по горизонтали от левого края.</param>
/// <param name="Y">Положение по вертикали от верхнего края.</param>
/// <param name="Action">Переход без боя, обычный противник или босс.</param>
/// <param name="Enemy">Имя учебного противника. Для перехода оставляется пустым.</param>
public sealed record Waypoint(string Label, int X, int Y, WaypointAction Action, string Enemy = "")
{
    /// <summary>Проверяет одну строку. Номер отсчитывается с единицы, как в редакторе.</summary>
    internal void Check(int number, bool dungeon)
    {
        string title = $"Точка {number}";
        PveProfile.Text(Label, title);
        PveProfile.Range(X, 0, 100, title + " · X");
        PveProfile.Range(Y, 0, 100, title + " · Y");
        if (!Enum.IsDefined(Action) || (!dungeon && Action == WaypointAction.Boss))
            throw new InvalidDataException($"{title} · выберите доступное действие.");
        if (Action != WaypointAction.Travel)
            PveProfile.Text(Enemy, title + " · противник");
        else if (Enemy != "")
            throw new InvalidDataException($"{title} · для перехода не нужен противник.");
    }
}

/// <summary>Сохранённая последовательность переходов и боёв. Порядок и повторные посещения важны.</summary>
public sealed record FarmRoute(string Name, string Area, int Repeats, ImmutableArray<Waypoint> Points)
{
    /// <summary>Лимит активного времени важнее числа запрошенных повторов.</summary>
    public int Minutes { get; init; } = 30;

    /// <summary>Сбор учебной добычи после подтверждённого боя.</summary>
    public bool Loot { get; init; } = true;

    /// <summary>Шкуры доступны только на открытом маршруте после обычного сбора.</summary>
    public bool Skin { get; init; }

    /// <summary>Название материала для отчёта по профессии. В обычном PvE не используется.</summary>
    public string Material { get; init; } = "";

    /// <summary>Учебное количество ткани или кожи с одной успешно обработанной цели.</summary>
    public int Units { get; init; } = 2;

    /// <summary>Верхняя граница длины пути в одном профиле.</summary>
    public const int MaxPoints = 32;

    /// <summary>Отсекает незавершённые пути перед сохранением, загрузкой с диска и запуском.</summary>
    internal void Check(bool dungeon)
    {
        PveProfile.Text(Name, "Название маршрута");
        PveProfile.Text(Area, dungeon ? "Подземелье" : "Зона");
        PveProfile.Range(Units, 1, 20, "Материал с одной цели");
        if (Material != "") PveProfile.Text(Material, "Материал");
        PveProfile.Range(Repeats, 1, 20, "Количество повторов");
        PveProfile.Range(Minutes, 1, 180, "Лимит времени");
        if (Skin && (dungeon || !Loot))
            throw new InvalidDataException("Для снятия шкур выберите фарм мобов и включите сбор добычи.");
        if (Points.IsDefault || Points.Length is < 2 or > MaxPoints)
            throw new InvalidDataException($"Запишите от 2 до {MaxPoints} точек маршрута.");
        for (int i = 0; i < Points.Length; i++)
        {
            if (Points[i] == null)
                throw new InvalidDataException($"Не задана точка {i + 1}.");
            Points[i].Check(i + 1, dungeon);
        }
        if (dungeon && !Points.Any(point => point.Action == WaypointAction.Boss))
            throw new InvalidDataException("Добавьте хотя бы одну точку «Босс» в подземелье.");
        if (!dungeon && !Points.Any(point => point.Action == WaypointAction.Fight))
            throw new InvalidDataException("Добавьте хотя бы одну точку «Бой» для фарма мобов.");
    }
}

/// <summary>
/// Маршруты одного вида у пары персонаж и специализация. Все операции возвращают
/// новую копию. Исходный список остаётся целым до успешного сохранения профиля.
/// </summary>
public sealed record RouteBook(ImmutableArray<FarmRoute> Items, int Selected)
{
    /// <summary>Лимит относится к одному виду фарма у одного персонажа и специализации.</summary>
    public const int MaxRoutes = 16;

    /// <summary>После удаления последней записи запуск недоступен до создания новой.</summary>
    [JsonIgnore] public FarmRoute? Active => Items.IsDefaultOrEmpty ? null : Items[Selected];

    /// <summary>Проверяет выбор и уникальность названий без учёта регистра.</summary>
    internal void Check(bool dungeon)
    {
        if (Items.IsDefault || Items.Length > MaxRoutes ||
            (Items.IsEmpty ? Selected != -1 : Selected < 0 || Selected >= Items.Length))
            throw new InvalidDataException($"Проверьте выбор маршрута. В одном списке до {MaxRoutes} записей.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var route in Items)
        {
            if (route == null)
                throw new InvalidDataException("Пустой маршрут в списке.");
            route.Check(dungeon);
            if (!names.Add(route.Name.Trim()))
                throw new InvalidDataException($"Маршрут «{route.Name}» уже есть. Укажите другое название.");
        }
    }

    /// <summary>Не даём подменить профиль ткани маршрутом без сбора или наоборот.</summary>
    internal void CheckMaterial(bool skin)
    {
        Check(false);
        foreach (var route in Items)
        {
            PveProfile.Text(route.Material, "Материал");
            if (!route.Loot || route.Skin != skin)
                throw new InvalidDataException("Проверьте способ сбора материала на маршруте профессии.");
        }
    }

    /// <summary>Заменяет выбранную запись либо добавляет новую и делает её текущей.</summary>
    public RouteBook Save(FarmRoute route, bool add, bool dungeon)
    {
        if (!add && Active == null)
            throw new InvalidDataException("Сначала создайте маршрут.");
        var next = add ? new RouteBook(Items.Add(route), Items.Length)
            : this with { Items = Items.SetItem(Selected, route) };
        next.Check(dungeon);
        return next;
    }

    /// <summary>После удаления выбирает соседа. Пустой список сохраняется при перезапуске.</summary>
    public RouteBook RemoveSelected() => Active == null ? this :
        new(Items.RemoveAt(Selected), Math.Min(Selected, Items.Length - 2));

    /// <summary>
    /// Начальный пример для старого профиля. Переносим имена из прежней строки
    /// по порядку, включая повторный заход. Позиции на схеме условные.
    /// </summary>
    public static RouteBook FromHunt(HuntPlan hunt)
    {
        var places = hunt.Route.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (places.Length == 0)
            places = ["Поляна", "Овраг", "Ручей"];
        if (places.Length == 1)
            places = ["Старт", places[0]];
        var points = ImmutableArray.CreateBuilder<Waypoint>();
        var target = HuntPlan.Names(hunt.Species).Except(HuntPlan.Names(hunt.Exclude),
            StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "Волк";
        int count = Math.Min(places.Length, FarmRoute.MaxPoints);
        for (int i = 0; i < count; i++)
        {
            double angle = Math.PI * 2 * i / count;
            int x = 50 - (int)Math.Round(38 * Math.Cos(angle));
            int y = 50 - (int)Math.Round(37 * Math.Sin(angle));
            points.Add(new(places[i], x, y, WaypointAction.Fight, target));
        }
        return new([new("Лесной круг", hunt.Zone, 1, points.ToImmutable())
            { Minutes = hunt.Minutes, Loot = hunt.Loot, Skin = hunt.Skin && hunt.Loot }], 0);
    }

    /// <summary>Вымышленные места и количество материала можно заменить через редактор.</summary>
    public static RouteBook MaterialExample(bool skin)
    {
        string target = skin ? "Волк" : "Разбойник";
        var route = new FarmRoute(skin ? "Охота у ручья" : "Лагерь разбойников",
            skin ? "Сосновый бор" : "Старая дорога", 1,
            [
                new("Тропа", 9, 66, WaypointAction.Travel),
                new(skin ? "Поляна" : "Застава", 34, 23, WaypointAction.Fight, target),
                new(skin ? "Овраг" : "Склад", 61, 73, WaypointAction.Fight, target),
                new(skin ? "Ручей" : "У костра", 89, 28, WaypointAction.Fight, target)
            ])
        {
            Skin = skin, Material = skin ? "Тонкая кожа" : "Льняная ткань", Units = 2
        };
        return new([route], 0);
    }

    /// <summary>Пример отдельного похода без регистрации и ожидания приглашения.</summary>
    public static RouteBook DungeonExample() => new([new("Путь к хранителю", DungeonPlan.Mine, 1,
    [
        new("Вход", 8, 73, WaypointAction.Travel),
        new("Ворота", 28, 26, WaypointAction.Fight, "Страж у ворот"),
        new("Нижний зал", 52, 61, WaypointAction.Fight, "Часовой"),
        new("Алтарь", 73, 20, WaypointAction.Boss, "Хранитель янтаря"),
        new("Выход", 92, 72, WaypointAction.Travel)
    ])], 0);
}
