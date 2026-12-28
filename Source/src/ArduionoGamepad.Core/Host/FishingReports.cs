using System.Globalization;
using System.Text.Json;
using ArduionoGamepad.Core.Logic;

namespace ArduionoGamepad.Core.Host;

// Записывает итог пробной рыбалки. Повторная запись того же сеанса не должна создавать второй результат.

/// <summary>Сохранение итогов учебной рыбалки в папке Reports.</summary>
public static class FishingReports
{
    /// <summary>Возвращает путь к отчёту. Повторная запись допустима только при полном совпадении содержимого.</summary>
    public static string Save(string dataDirectory, FishingReport report)
    {
        string stamp = report.CreatedAt.UtcDateTime.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        string path = Path.Combine(Path.GetFullPath(dataDirectory), "Reports", $"fishing-{stamp}Z-{report.Id:N}.json");
        try
        {
            DemoFiles.Save(path, report, overwrite: false);
        }
        catch (IOException) when (File.Exists(path))
        {
            // Повторное сохранение того же отчёта допустимо. Если содержимое отличается, сохраняем старый файл.
            byte[] expected = JsonSerializer.SerializeToUtf8Bytes(report, DemoFiles.Json);
            if (new FileInfo(path).Length != expected.Length || !File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
                throw;
        }
        return path;
    }
}
