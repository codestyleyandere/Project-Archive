using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ArduionoGamepad.Core.Host;

// Общий формат локальных файлов. Сначала пишем временную копию, затем заменяем целевой файл целиком.

internal static class DemoFiles
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic,
            UnicodeRanges.GeneralPunctuation, UnicodeRanges.Latin1Supplement),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter() }
    };

    // Записываем во временный файл в той же папке. Заменяем целевой файл только после полного сброса данных на диск.
    internal static void Save<T>(string path, T data, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string pending = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, data, Json);
                file.Flush(flushToDisk: true);
            }
            File.Move(pending, path, overwrite);
        }
        finally
        {
            if (File.Exists(pending))
                File.Delete(pending);
        }
    }
}
