using System.ComponentModel;
using ArduionoGamepad.Core.Memory;
using ArduionoGamepad.Core.Readers;

namespace ArduionoGamepad.Tools.OffsetProbe;

// Локальная проверка каталога и тестового образца. Неподтверждённые записи остаются явно отмеченными.

/// <summary>Проверка локального справочника и тестовых данных с отдельным потоком для ошибок.</summary>
public static class ProbeCommand
{
    private const string Usage = """
        ArduionoGamepad.Tools.OffsetProbe.exe [--status | --resolve ИМЯ | --dump | --help]
          --status       Показать статусы записей из копии OFFSETS.md рядом с EXE.
          --resolve ИМЯ  Проверить запись только на встроенном тестовом модуле.
          --dump         Показать собственный тестовый буфер в hex.
        Коды выхода: 0 — успех, 1 — ошибка данных, 2 — неверные аргументы,
        3 — отсутствует подтверждённая запись или полное совпадение.
        """;

    /// <summary>Возвращает код результата проверки. Неподтверждённые записи не считаются готовыми данными.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is ["--help"] or ["-h"])
        {
            output.WriteLine(Usage);
            return 0;
        }
        if (args is not ([] or ["--status"] or ["--dump"] or ["--resolve", _]) ||
            (args.Length == 2 && string.IsNullOrWhiteSpace(args[1])))
        {
            error.WriteLine(Usage);
            return 2;
        }

        output.WriteLine("ArduionoGamepad 5.4.8 · OffsetProbe · Локальная диагностика без подключения к игре");
        try
        {
            if (args is [] or ["--status"])
                return Status(OffsetsResolver.Load(), output);

            using var module = new ProcessMemory("ArduionoGamepad | test module"u8);
            output.WriteLine($"Тестовый модуль в текущем процессе · База 0x{module.MainModuleBase:X} · " +
                             $"Размер {module.MainModuleSize} байт");
            if (args is ["--dump"])
            {
                byte[] sample = module.ReadBytes(module.MainModuleBase, module.MainModuleSize);
                for (int i = 0; i < sample.Length; i += 16)
                {
                    int length = Math.Min(16, sample.Length - i);
                    output.WriteLine($"+{i:X4}  {Convert.ToHexString(sample, i, length)}");
                }
                return 0;
            }

            nuint result = OffsetsResolver.Load().Resolve(args[1], module);
            output.WriteLine($"{args[1]} · Смещение в тестовом буфере +0x{result - module.MainModuleBase:X}");
            return 0;
        }
        catch (OffsetMissingException ex)
        {
            error.WriteLine($"{nameof(OffsetMissingException)} — {ex.Message}");
            return 3;
        }
        catch (Exception ex) when (ex is FormatException or IOException or InvalidDataException
                                   or UnauthorizedAccessException or Win32Exception)
        {
            error.WriteLine($"Ошибка диагностики. {ex.Message}");
            return 1;
        }
    }

    // Показываем статусы таблицы как есть. Код 3 означает, что часть сведений ещё отсутствует.
    private static int Status(OffsetsResolver resolver, TextWriter output)
    {
        int total = 0, missing = 0;
        foreach (string name in resolver.Names)
        {
            bool verified = resolver.IsVerified(name);
            output.WriteLine($"{(verified ? "VERIFIED" : "TBD"),-8}  {name}");
            if (!verified)
                missing++;
            total++;
        }
        output.WriteLine($"Всего {total} · Подтверждено по таблице {total - missing} · Ожидают данных {missing}");
        return missing == 0 ? 0 : 3;
    }
}
