using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Model;

namespace ArduionoGamepad.Host;

// Просмотр и изменение профилей из консоли. Использует то же хранилище, что и графическое окно.

internal static class ProfileConsole
{
    internal static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "Data");
    internal static readonly ProfileStore Profiles = new(DataDirectory);
    private const string Usage =
        "ArduionoGamepad.Host.exe --profiles [mining|herbalism|fishing] [--character ИМЯ] [--profile 1|2] [--toggle 1..4]";

    // Разбирает параметры команды профилей. При простом просмотре не создаёт файл.
    internal static int Run(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }
        try
        {
            Profession? profession = args.FirstOrDefault() switch
            {
                "mining" => Profession.Mining,
                "herbalism" => Profession.Herbalism,
                "fishing" => Profession.Fishing,
                _ => null
            };
            int? number = null, toggle = null;
            string? name = null;
            for (int i = profession.HasValue ? 1 : 0; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException(Usage);
                string value = args[i + 1];
                switch (args[i])
                {
                    case "--character" when name is null: name = value; break;
                    case "--profile" when number is null && int.TryParse(value, out int p): number = p; break;
                    case "--toggle" when toggle is null && int.TryParse(value, out int t): toggle = t; break;
                    default: throw new ArgumentException(Usage);
                }
            }

            bool edit = name is not null || number.HasValue || toggle.HasValue;
            var current = edit ? Profiles.Change(name, profession, number, toggle) : Profiles.Current();
            Console.WriteLine($"Персонаж · {current.Name} · Остановлено");
            foreach (var job in Enum.GetValues<Profession>())
                if (profession is null || profession == job)
                    Show(current, job);
            if (edit)
                Console.WriteLine("Настройки сохранены.");
            return 0;
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Не удалось открыть профили. {error.Message}");
            return 1;
        }
    }

    // Печатаем те же названия и номера флажков, которые используются в графическом окне.
    private static void Show(CharacterProfiles character, Profession job)
    {
        var info = ProfessionInfo.For(job);
        var choice = character.Get(job);
        Console.WriteLine($"\n{info.Title} · Профиль {choice.Number} · {info.ProfileName(choice.Number)}");
        Print(1, info.Option1, choice.First);
        Print(2, info.Option2, choice.Second);
        Print(3, info.Option3, choice.Third);
        Print(4, ProfessionInfo.Bags, choice.StopWhenFull);

        static void Print(int index, string label, bool enabled) =>
            Console.WriteLine($"  {index}  [{(enabled ? "x" : " ")}] {label}");
    }

    // Изменения в интерактивном меню записываются по одному через ProfileStore.
    internal static bool Edit()
    {
        var current = Profiles.Current();
        Console.WriteLine($"\n{current.Name} · Настройки · Демо");
        Console.WriteLine("1 — Горное дело · 2 — Травничество · 3 — Рыбалка · Esc — назад");
        Profession? job = null;
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.KeyChar == '\u0003' || (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control)))
                return false;
            if (key.Key == ConsoleKey.Escape)
                return true;
            if (job is null)
            {
                job = key.KeyChar switch
                {
                    '1' => Profession.Mining,
                    '2' => Profession.Herbalism,
                    '3' => Profession.Fishing,
                    _ => null
                };
                if (!job.HasValue)
                    continue;
            }
            else if (key.KeyChar is 'p' or 'P' or 'з' or 'З' || key.Key == ConsoleKey.P)
                current = Profiles.Change(profession: job, profile: 3 - current.Get(job.Value).Number);
            else if (key.KeyChar is >= '1' and <= '4')
                current = Profiles.Change(profession: job, toggle: key.KeyChar - '0');
            else
                continue;
            Show(current, job.Value);
            Console.WriteLine("P/З — сменить профиль · 1–4 — флажки · Esc — назад · Изменения сохраняются сразу");
        }
    }
}
