using System.Text;
using ArduionoGamepad.Core.Host;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Поведение окна при чтении локальных файлов и изменении их доступности.</summary>
public sealed class ClientLogTests : IDisposable
{
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"client-{Guid.NewGuid():N}");
    // Отдельный тестовый каталог с имитацией установки.
    private string Game => Path.Combine(_root, "Игра");
    // Каталог для проверки сохранения выбора пользователя.
    private string Data => Path.Combine(_root, "Data");
    private const string Login = "12/27 19:15:21.342  LOGIN: COP_LOGIN_CHARACTER name=Дуб 10.0.0.1\r\n";
    private const string Hit = "2/7 9:00:00.123  SPELL_DAMAGE,123,\"Искра\",456\n";
    // При необходимости создаёт журнал и снимает начальное состояние.
    private ClientLog Read(ClientLogKind kind = ClientLogKind.Connection, string? initial = null)
    {
        var log = new ClientLog(Game, kind);
        if (initial != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(log.FilePath)!);
            File.WriteAllText(log.FilePath, initial);
        }
        log.Poll();
        return log;
    }

    /// <summary>Проверка отсутствующего каталога не создаёт его на диске.</summary>
    [Fact]
    public void MissingFolderCreatesNothingAndCannotBeMistakenForAClient()
    {
        Assert.Null(ClientInstallation.Inspect(Game));
        var log = Read();
        Assert.Equal(LogStatus.Missing, log.Status);
        Assert.Null(log.Updated);
        Assert.Empty(log.Events);
        Assert.Null(new ClientSettingsStore(Data).Load());
        Assert.False(Directory.Exists(_root));
    }

    /// <summary>Одного совпадения имени исполняемого файла недостаточно.</summary>
    [Fact]
    public void ALocalExecutableWithTheRightNameAloneDoesNotIdentifyWoW()
    {
        Directory.CreateDirectory(Game);
        File.Copy(typeof(ClientLog).Assembly.Location, Path.Combine(Game, "Wow-64-dev.exe"));
        Assert.Null(ClientInstallation.Inspect(Game));
    }

    /// <summary>Относительные и сетевые пути отклоняются до чтения.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Logs")]
    [InlineData("..")]
    [InlineData(@"\\example\directory")]
    [InlineData(@"\\?\C:\test")]
    public void RefusesRelativeAndNetworkPathsBeforeOpeningFiles(string input)
    {
        Assert.Throws<InvalidDataException>(() => new ClientLog(input, ClientLogKind.Combat));
        Assert.Throws<InvalidDataException>(() => ClientInstallation.Inspect(input));
        Assert.Throws<InvalidDataException>(() => new ClientSettingsStore(Data).Save(new(input, ClientLogKind.Connection)));
        Assert.False(Directory.Exists(_root));
    }

    /// <summary>История отделена от новых событий, неполные строки ждут продолжения.</summary>
    [Fact]
    public void FirstObservationIsHistoryAndOnlyCompleteAppendsCountOnce()
    {
        var log = Read(initial: "\uFEFF" + Login);
        Assert.Equal(LogStatus.Available, log.Status);
        var existing = Assert.Single(log.Events);
        Assert.True(existing.History);
        Assert.Equal("12/27 19:15:21.342", existing.Stamp);
        Assert.Equal("Запись о входе персонажа", existing.Message);
        byte[] append = Encoding.UTF8.GetBytes("12/28/26 00:01:02  LOGIN: COP_GET_CHARACTERS Имя\n");
        using var writer = new FileStream(log.FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
        int first = append.Length - 2;
        writer.Write(append, 0, first);
        writer.Flush();
        log.Poll();
        Assert.Single(log.Events);
        Assert.Equal(0, log.NewCount);
        writer.Write(append, first, append.Length - first);
        writer.Flush();
        log.Poll();
        log.Poll();
        Assert.Equal(1, log.HistoryCount);
        Assert.Equal(1, log.NewCount);
        Assert.Equal(0, log.Unrecognized);
        Assert.False(log.Events.Last().History);
        Assert.Equal("Запрос списка персонажей", log.Events.Last().Message);
        Assert.DoesNotContain("10.0", string.Join(' ', log.Events));
        Assert.DoesNotContain("Дуб", string.Join(' ', log.Events));
        Assert.DoesNotContain("Имя", string.Join(' ', log.Events));
    }

    /// <summary>Исчезновение и возврат файла не оставляют устаревших записей.</summary>
    [Fact]
    public void FilesAppearAndDisappearWithoutRetainingStaleRecords()
    {
        var log = Read(ClientLogKind.Combat);
        Directory.CreateDirectory(Path.GetDirectoryName(log.FilePath)!);
        File.WriteAllText(log.FilePath, Hit);
        log.Poll();
        Assert.True(Assert.Single(log.Events).History);
        File.Delete(log.FilePath);
        log.Poll();
        Assert.Empty(log.Events);
        Assert.Equal(LogStatus.Missing, log.Status);
        Assert.Null(log.Updated);
        File.WriteAllText(log.FilePath, Hit + Hit);
        log.Poll();
        Assert.Equal(2, log.HistoryCount);
        Assert.Equal(0, log.NewCount);
    }

    /// <summary>Замена содержимого и усечение сбрасывают позицию чтения.</summary>
    [Fact]
    public void TruncationAndInPlaceRewritesInvalidatePosition()
    {
        var log = Read(ClientLogKind.Combat, Hit + Hit);
        File.WriteAllText(log.FilePath, Hit);
        log.Poll();
        Assert.Equal(1, log.HistoryCount);
        var changed = Hit.Replace("SPELL_DAMAGE", "SWING_DAMAGE");
        Assert.Equal(changed.Length, Hit.Length);
        File.WriteAllText(log.FilePath, changed);
        log.Poll();
        var replacement = Assert.Single(log.Events);
        Assert.Equal("Урон в ближнем бою", replacement.Message);
        Assert.True(replacement.History);
        Assert.Equal(0, log.NewCount);
    }

    /// <summary>Кратковременная блокировка не дублирует прочитанные события.</summary>
    [Fact]
    public void LockIsTemporaryAndDoesNotDuplicateEarlierEvents()
    {
        var log = Read(initial: Login);
        using (File.Open(log.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            log.Poll();
            Assert.Equal(LogStatus.Busy, log.Status);
        }
        File.AppendAllText(log.FilePath, Login);
        log.Poll();
        Assert.Equal(LogStatus.Available, log.Status);
        Assert.Equal(1, log.HistoryCount);
        Assert.Equal(1, log.NewCount);
        Assert.Equal(Login + Login, File.ReadAllText(log.FilePath));
    }

    /// <summary>Фильтр показывает знакомые записи выбранного журнала.</summary>
    [Fact]
    public void OnlyKnownEventsFromTheChosenFileAreVisible()
    {
        var log = Read(ClientLogKind.Combat, Hit + Login + "invalid\n" +
            "2/7 26:09:01  SPELL_DAMAGE,broken\n2/7 10:00:01  UNKNOWN,private\n" +
            "2/7 10:00:02  SPELL_HEAL,local\n2/7 10:00:03  UNIT_DIED,local\n");
        Assert.Equal(4, log.Unrecognized);
        Assert.Equal(["Урон от заклинания", "Лечение", "Гибель участника"], log.Events.Select(e => e.Message));
        Assert.DoesNotContain("Искра", string.Join(' ', log.Events));
        Assert.Equal(LogStatus.Missing, Read().Status);
        Assert.Throws<ArgumentOutOfRangeException>(() => new ClientLog(Game, (ClientLogKind)33));
    }

    /// <summary>Начало обрезанного фрагмента не принимается за целую строку.</summary>
    [Fact]
    public void LargeLogHasBoundedPreviewAndIgnoresCutFirstRecord()
    {
        var log = Read(ClientLogKind.Combat, new string('x', 72000) + Hit + string.Concat(Enumerable.Repeat(Hit, 61)));
        log.Poll();
        Assert.True(log.Limited);
        Assert.Equal(40, log.Events.Count);
        Assert.Equal(61, log.HistoryCount);
        Assert.Equal(0, log.Unrecognized);
        File.AppendAllText(log.FilePath, Hit);
        log.Poll();
        Assert.Equal(40, log.Events.Count);
        Assert.Equal(1, log.NewCount);
        Assert.False(log.Events.Last().History);
    }

    /// <summary>В настройки не попадают события и команда запуска наблюдения.</summary>
    [Fact]
    public void PreferencesDoNotContainEventsOrActivateObservation()
    {
        var log = Read(initial: Login);
        var settings = new ClientSettings(Game, ClientLogKind.Combat);
        var store = new ClientSettingsStore(Data);
        store.Save(settings);
        Assert.Equal(settings, new ClientSettingsStore(Data).Load());
        Assert.Single(Directory.GetFiles(Data));
        Assert.DoesNotContain("Дуб", File.ReadAllText(store.FilePath));
        Assert.DoesNotContain("COP_LOGIN", File.ReadAllText(store.FilePath));
        Assert.DoesNotContain("19:15", File.ReadAllText(store.FilePath));
        Assert.Equal(Login, File.ReadAllText(log.FilePath));
        new ClientSettingsStore(Data).Save(settings with { Journal = ClientLogKind.Connection });
        Assert.Throws<InvalidDataException>(() => store.Save(settings));
        Assert.Equal(ClientLogKind.Connection, new ClientSettingsStore(Data).Load()!.Journal);
    }

    /// <summary>Повреждённый файл и новая версия настроек защищены от замены.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("""{"version":1,"settings":{"folder":"Logs","journal":"Combat"}}""")]
    [InlineData("""{"version":2,"settings":null}""")]
    public void InvalidOrNewerSettingsAreNeverOverwritten(string damaged)
    {
        Directory.CreateDirectory(Data);
        var store = new ClientSettingsStore(Data);
        File.WriteAllText(store.FilePath, damaged);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Throws<InvalidDataException>(() => store.Save(new(Game, ClientLogKind.Connection)));
        Assert.Equal(damaged, File.ReadAllText(store.FilePath));
    }

    /// <summary>Удаляет только временную установку и настройки этого теста.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
