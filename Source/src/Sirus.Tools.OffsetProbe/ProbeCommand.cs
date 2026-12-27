using System.ComponentModel;
using Sirus.Core.Memory;
using Sirus.Core.Readers;

namespace Sirus.Tools.OffsetProbe;

public static class ProbeCommand
{
    private const string Usage = """
        Sirus.Tools.OffsetProbe.exe [--status | --resolve ИМЯ | --dump | --help]
          --status       Показать статусы записей из копии OFFSETS.md рядом с EXE.
          --resolve ИМЯ  Проверить запись только на встроенном тестовом модуле.
          --dump         Показать собственный тестовый буфер в hex.
        Коды выхода: 0 — успех, 1 — ошибка данных, 2 — неверные аргументы,
        3 — отсутствует подтверждённая запись или полное совпадение.
        """;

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

        output.WriteLine("Sirus 5.4.8 · OffsetProbe · Локальная диагностика без подключения к игре");
        try
        {
            if (args is [] or ["--status"])
                return Status(OffsetsResolver.Load(), output);

            using var module = new ProcessMemory("Sirus 5.4.8 | local test module"u8);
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
