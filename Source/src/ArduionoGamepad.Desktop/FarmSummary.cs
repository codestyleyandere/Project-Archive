using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Logic.Pvp;
using ArduionoGamepad.Core.Model;
using ArduionoGamepad.Core.Model.Farming;

namespace ArduionoGamepad.Desktop;

/// <summary>Краткий предпросмотр до загрузки. Он не меняет ротацию, выбор пути или список вещей.</summary>
internal static class FarmSummary
{
    // Выводим параметры выбранного семейства без имён владельцев и истории.
    internal static string Describe(FarmSetup setup) => setup switch
    {
        ProfessionSetup job => Gathering(job),
        PveSetup trial => Trial(trial) + RotationLine(trial.Rotation),
        PvpSetup match => Match(match) + RotationLine(match.Rotation),
        _ => "Проверьте формат профиля."
    };

    // Пустое название ротации не должно превращаться в вымышленное назначение.
    private static string RotationLine(string? rotation) => rotation == null ? "" : $"\nРотация · {rotation}";

    // Для первых трёх профессий показываем названия включённых параметров, а не номера флажков.
    private static string Gathering(ProfessionSetup setup)
    {
        var info = ProfessionInfo.For(setup.Job);
        var choice = setup.Choice;
        var options = new List<string>();
        if (choice.First) options.Add(info.Option1);
        if (choice.Second) options.Add(info.Option2);
        if (choice.Third) options.Add(info.Option3);
        if (choice.StopWhenFull) options.Add(ProfessionInfo.Bags);
        return info.ProfileName(choice.Number) + "\n" +
            (options.Count == 0 ? "Все параметры выключены" : string.Join(" · ", options));
    }

    // Показываем сведения текущей формы. Для распыления выделяем оба списка вещей.
    private static string Trial(PveSetup setup)
    {
        if (setup.Route is { } route)
        {
            string resource = route.Material == "" ? "" : $" · {route.Material} ×{route.Units}";
            return $"{route.Name} · {route.Area}{resource}\nТочек · {route.Points.Length}   Повторов · {route.Repeats}   До {route.Minutes} мин";
        }
        if (setup.Hunt is { } hunt)
        {
            string goal = setup.Mode == PveMode.Skin ? $"Кожа · {hunt.SkinGoal}" : hunt.Goal switch
            {
                HuntGoal.Kills => $"Победы · {hunt.Amount}", HuntGoal.Leather => $"Кожа · {hunt.Amount}",
                HuntGoal.Loot => $"Добыча · {hunt.Amount}", _ => $"Время · {hunt.Minutes} мин"
            };
            return $"{hunt.Zone} · {hunt.Species}\n{goal}   Радиус · {hunt.Radius} м   Резерв мест · {hunt.Reserve}";
        }
        if (setup.Salvage is { } items)
        {
            static string List(string names) => string.IsNullOrWhiteSpace(names) ? "пусто" : names;
            string mode = items.Mode switch
            {
                SalvageMode.Off => "Выключено", SalvageMode.Batch => "Ручная партия", _ => "Только новая добыча"
            };
            return $"{mode} · уровни {items.MinLevel}–{items.MaxLevel}\nРазрешить · {List(items.Allow)}\nНикогда · {List(items.Never)}";
        }
        if (setup.Quest is { } quest)
            return $"{quest.Story.Name} · {quest.Zone} · до {quest.Target} ур.";
        if (setup.Dungeon is { } dungeon)
            return $"{dungeon.RoleName} · походов до {dungeon.Limit}\n{string.Join(" · ", dungeon.Maps)}";
        if (setup.Leveling is { } level)
            return level.Job == SideJob.Quests ? "До 40-го уровня · квесты и очередь" : "До 40-го уровня · охота и очередь";
        return "Профиль без параметров";
    }

    // Формируем подпись карты, роли и лимита по тем же правилам, что в самом матче.
    private static string Match(PvpSetup setup)
    {
        var preview = setup.Apply(new PvpProfile("Профиль", "Проверка", null) { Mode = setup.Mode });
        string map = preview.Mode != PvpMode.Arena && preview.Map is BattleMap.Alternate or BattleMap.Both
            ? preview.Map == BattleMap.Alternate ? "Чередование карт" : "Две очереди"
            : preview.MapTitle(1);
        return $"{map} · {preview.RoleName} · матчей до {preview.Matches}";
    }
}
