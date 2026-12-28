using System.Globalization;
using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic;

namespace ArduionoGamepad.Host;

// Переводит аргументы пробной рыбалки в настройки локального примера и выводит итог.

internal static class FishingConsole
{
    private const string Help = """
        ArduionoGamepad.Host.exe --fishing [параметры]
          --goal N        Цель по количеству нужной рыбы (по умолчанию 3)
          --minutes N     Лимит активных минут, без учёта паузы
          --reserve N     Резерв мест в сумках (по умолчанию 0)
          --free N        Начальное число мест (18). Слово unknown означает «Нет данных»
          --bait N        Начальный запас наживки (5)
          --spare N       Дополнительный запас для обновления наживки (0)
          --rod-loss      Смоделировать потерю и замену удочки на четвёртой минуте
        Профиль берётся из локальных настроек. Время сценария проходит без ожидания.
        """;

    // Собирает план из аргументов и активного персонажа, запускает локальный пример и сохраняет итог.
    internal static int Run(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Help);
            return 0;
        }
        try
        {
            int goal = 3, reserve = 0, bait = 5, spare = 0;
            int? free = 18;
            TimeSpan? limit = null;
            var seen = new HashSet<string>();
            for (int i = 0; i < args.Length; i++)
            {
                string option = args[i];
                if (!seen.Add(option))
                    throw new ArgumentException($"Параметр {option} повторяется.");
                if (option == "--rod-loss")
                    continue;
                if (++i == args.Length)
                    throw new ArgumentException($"Не указано значение {option}.");
                if (option == "--free" && args[i] == "unknown")
                {
                    free = null;
                    continue;
                }
                if (!int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                    throw new ArgumentException($"Ожидается целое неотрицательное число для {option}.");
                switch (option)
                {
                    case "--goal" when value > 0: goal = value; break;
                    case "--minutes" when value > 0: limit = TimeSpan.FromMinutes(value); break;
                    case "--free": free = value; break;
                    case "--reserve": reserve = value; break;
                    case "--bait": bait = value; break;
                    case "--spare": spare = value; break;
                    default: throw new ArgumentException($"Неизвестный параметр или недопустимое значение {option}.");
                }
            }

            var character = ProfileConsole.Profiles.Current();
            var plan = new FishingPlan(character, goal, limit, reserve, free, bait, spare);
            var report = FishingTrial.Run(plan, lostRod: seen.Contains("--rod-loss"));
            Print(report);
            string saved = FishingReports.Save(ProfileConsole.DataDirectory, report);
            Console.WriteLine($"Отчёт сохранён · {saved}");
            return 0;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            Console.Error.WriteLine(Help);
            return 2;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Ошибка работы с локальными данными. {error.Message}");
            return 1;
        }
    }

    // Разделяем журнал, расход наживки и целевой улов в итоговой сводке.
    private static void Print(FishingReport report)
    {
        var result = report.Result;
        var session = result.Session;
        Console.WriteLine($"\nРыбалка · Демо · {report.Character} · {report.Profile}");
        Console.WriteLine("Журнал событий · Время сценария, без ожидания");
        foreach (var entry in session.Entries)
        {
            string message = entry.Kind switch
            {
                JournalKind.Skip => $"Пропуск · {entry.Text}",
                JournalKind.Error => $"Ошибка · {entry.Text}",
                JournalKind.Stop => "Остановлено",
                _ => entry.Text
            };
            Console.WriteLine($"  {entry.At:c}  {message}");
        }
        string rate = result.PerActiveHour?.ToString("0.##", CultureInfo.CurrentCulture) ?? "—";
        Console.WriteLine("\nИтог сеанса · Рыбалка · Демо");
        Console.WriteLine($"Нужная рыба · {result.Collected} из {result.Goal} · Недобор {result.Missing}");
        Console.WriteLine($"Забросов {report.Casts} · Удачных {report.SuccessfulCasts} · Без улова {report.EmptyCasts}");
        Console.WriteLine($"Посторонних предметов {report.OtherItems} · Пропусков {report.Skipped} · Ошибок {report.Errors}");
        Console.WriteLine($"Наживка · Осталось {report.BaitLeft} шт. · Свободно в сумках · {result.SlotsText}");
        Console.WriteLine($"Работа {session.Active:c} · Пауза {session.Paused:c} · Всего {session.Elapsed:c}");
        Console.WriteLine($"Нужных рыб в час · {rate}");
        Console.WriteLine($"Причина остановки · {session.Reason}");
    }
}
