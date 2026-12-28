using System.Text;
using System.Text.Json;
using ArduionoGamepad.Core.Diagnostics;
using ArduionoGamepad.Core.Host;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Чтение локальной конфигурации с сохранением пользовательского файла при ошибке.</summary>
public sealed class ClientProfileTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"profile-{Guid.NewGuid():N}");
    // Путь к образцу настроек внутри временной папки.
    private string Config => Path.Combine(_root, ClientProfile.FileName);
    // Сериализует конфигурацию для проверки чтения с диска.
    private static string Document(ClientProfile profile) => JsonSerializer.Serialize(profile,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

    // Записывает тестовый вариант конфигурации.
    private void Write(string text)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Config, text, Encoding.UTF8);
    }

    /// <summary>Стандартный выбор не создаёт файл в пустой установке.</summary>
    [Fact]
    public void DefaultProfileKeepsExistingClientNamesAndDoesNotWriteToDisk()
    {
        var profile = ClientProfile.Load(_root);
        Assert.Same(ClientProfile.Default, profile);
        Assert.Equal("5.4.8.18414", profile.ExpectedVersion);
        Assert.Equal("World of Warcraft", profile.WindowTitle);
        Assert.Equal("Wow-64-dev.exe", profile.Executables[0]);
        Assert.Equal("connection.log", profile.Journal(ClientLogKind.Connection));
        Assert.Equal("WoWCombatLog.txt", profile.Journal(ClientLogKind.Combat));
        Assert.Equal(2, profile.RefreshSeconds);
        Assert.False(Directory.Exists(_root));
    }

    /// <summary>Замена имён файлов сохраняет пользовательский выбор журнала.</summary>
    [Fact]
    public void FileAndLogNamesCanChangeTogetherWithoutChangingClientSettings()
    {
        var profile = ClientProfile.Default with
        {
            Name = "Локальная версия", ProductName = "ArduionoGamepad", WindowTitle = "Окно игры",
            Executables = ["Пример.exe"], LogDirectory = "Журналы", ConnectionLog = "вход.txt",
            CombatLog = "бой.log", RefreshSeconds = 4
        };
        Write("// Комментарий на русском\n" + Document(profile));
        var loaded = ClientProfile.Load(_root);
        Assert.Equal(Document(profile), Document(loaded));
        File.Copy(typeof(ClientLog).Assembly.Location, Path.Combine(_root, "Пример.exe"));
        Assert.Null(ClientInstallation.Inspect(_root));
        Assert.Equal("Пример.exe", ClientInstallation.Inspect(_root, loaded)?.FileName);
        var log = new ClientLog(_root, ClientLogKind.Connection, loaded);
        Assert.Equal(Path.Combine(_root, "Журналы", "вход.txt"), log.FilePath);
        Directory.CreateDirectory(Path.GetDirectoryName(log.FilePath)!);
        File.WriteAllText(log.FilePath, "12/28 11:43:52.02  COP_CONNECT\n");
        log.Poll();
        Assert.Single(log.Events);
        Assert.False(File.Exists(new ClientSettingsStore(_root).FilePath));
    }

    /// <summary>Недопустимые имена отклоняются до использования.</summary>
    [Theory]
    [InlineData("../test.txt")]
    [InlineData(@"D:\test.log")]
    [InlineData("CON.log")]
    [InlineData("NUL.txt")]
    [InlineData("a.log:other.txt")]
    [InlineData("wrong.ini")]
    [InlineData("file\n.log")]
    [InlineData("WoWCombatLog.txt")]
    public void RejectsUnexpectedNames(string name)
    {
        Write(Document(ClientProfile.Default with { ConnectionLog = name }));
        Assert.Throws<InvalidDataException>(() => ClientProfile.Load(_root));
    }

    /// <summary>Неверные ссылки или версия не приводят к перезаписи оригинала.</summary>
    [Fact]
    public void BadReferencesAndUnsupportedVersionsAreRejectedWithoutOverwriting()
    {
        var valid = ClientProfile.Default;
        foreach (var changed in new[]
        {
            valid with { LogDirectory = ".." }, valid with { Executables = [] },
            valid with { Executables = ["launcher.bat"] }, valid with { RefreshSeconds = 0 },
            valid with { RefreshSeconds = 61 }, valid with { ExpectedVersion = "5.4.8" },
            valid with { WindowTitle = " " }, valid with { Version = 2 }
        })
        {
            var json = Document(changed);
            Write(json);
            Assert.Throws<InvalidDataException>(() => ClientProfile.Load(_root));
            Assert.Equal(json, File.ReadAllText(Config));
        }
        foreach (string bad in new[] { "{", "null", "{}", new string(' ', 17000),
                     "{\"version\":1," + Document(valid)[1..], "{\"extra\":1," + Document(valid)[1..] })
        {
            Write(bad);
            Assert.Throws<InvalidDataException>(() => ClientProfile.Load(_root));
            Assert.Equal(bad, File.ReadAllText(Config));
        }
    }

    /// <summary>Убирает папку тестовой конфигурации.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
