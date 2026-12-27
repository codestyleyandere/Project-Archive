using System.Globalization;
using System.Text.Json;
using Sirus.Core.Logic;

namespace Sirus.Core.Host;

public static class FishingReports
{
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
            // Retrying a completed save is harmless. Never overwrite an existing, different report.
            byte[] expected = JsonSerializer.SerializeToUtf8Bytes(report, DemoFiles.Json);
            if (new FileInfo(path).Length != expected.Length || !File.ReadAllBytes(path).AsSpan().SequenceEqual(expected))
                throw;
        }
        return path;
    }
}
