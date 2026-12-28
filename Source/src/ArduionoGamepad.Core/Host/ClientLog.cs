using System.Diagnostics;
using ArduionoGamepad.Core.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ArduionoGamepad.Core.Host;

/// <summary>Свойства файла из выбранной установки. Наличие файла не означает, что игра запущена.</summary>
public sealed record ClientInstallation(string Folder, string FileName, string Version)
{
    /// <summary>Проверяет локальную папку по встроенному списку имён. Файлы не запускаются.</summary>
    public static ClientInstallation? Inspect(string folder) => Inspect(folder, ClientProfile.Default);

    /// <summary>Возвращает сведения о совпавшем продукте или отсутствие результата по выбранному профилю.</summary>
    public static ClientInstallation? Inspect(string folder, ClientProfile profile)
    {
        profile.Validate();
        string root = LocalFolder(folder);
        foreach (string name in profile.Executables)
        {
            string file = Path.Combine(root, name);
            if (!File.Exists(file))
                continue;
            var info = FileVersionInfo.GetVersionInfo(file);
            if (!string.Equals(info.ProductName?.Trim(), profile.ProductName, StringComparison.OrdinalIgnoreCase))
                continue;
            return new(root, name, $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}");
        }
        return null;
    }

    // Отсекает относительные, сетевые и пустые пути до работы с файлами.
    internal static string LocalFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path).StartsWith(@"\\"))
            throw new InvalidDataException("Выберите локальную папку клиента.");
        string root = Path.GetFullPath(path);
        if (new DriveInfo(Path.GetPathRoot(root)!).DriveType == DriveType.Network)
            throw new InvalidDataException("Выберите локальный диск.");
        return root;
    }
}

/// <summary>Источник событий для страницы наблюдения.</summary>
public enum ClientLogKind { Connection, Combat }
/// <summary>Различает первое ожидание, доступность, отсутствие и временную недоступность файла.</summary>
public enum LogStatus { Waiting, Available, Missing, Busy }
/// <summary>Краткая подпись события и отметка истории. Сырой текст строки не переносится в интерфейс.</summary>
public sealed record ClientEvent(string Stamp, string Message, bool History);

/// <summary>Постраничное чтение локального журнала с разделением старых и вновь дописанных строк.</summary>
public sealed class ClientLog
{
    private const int MaxBlock = 65536;
    private const int MaxPreview = 40;
    private static readonly Regex Stamp = new(
        @"^[ \t]*((?:0?[1-9]|1[0-2])/(?:0?[1-9]|[12][0-9]|3[01])(?:/[0-9]{2,4})?[ \t]{1,4}" +
        @"(?:[01]?[0-9]|2[0-3]):[0-5][0-9]:[0-5][0-9](?:\.[0-9]{1,6})?)[ \t]+",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
    private readonly List<ClientEvent> _preview = [];
    private readonly ClientLogKind _kind;
    private long _offset;
    private DateTime _created;
    private byte[] _anchorHash = [];
    private bool _opened, _skipFragment;

    /// <summary>Полное имя выбранного журнала на местном диске.</summary>
    public string FilePath { get; }
    /// <summary>Результат последней попытки чтения. Не определяет присутствие персонажа в игре.</summary>
    public LogStatus Status { get; private set; }
    /// <summary>Время изменения последнего доступного файла.</summary>
    public DateTime? Updated { get; private set; }
    /// <summary>Распознанные строки из первоначальной истории.</summary>
    public int HistoryCount { get; private set; }
    /// <summary>Распознанные события после начала наблюдения за текущим файлом.</summary>
    public int NewCount { get; private set; }
    /// <summary>Число непустых строк, для которых не удалось определить событие.</summary>
    public int Unrecognized { get; private set; }
    /// <summary>Часть большого файла пропущена из-за ограничения размера блока.</summary>
    public bool Limited { get; private set; }
    /// <summary>Ограниченная подборка последних событий только для чтения.</summary>
    public IReadOnlyList<ClientEvent> Events => _preview.AsReadOnly();

    /// <summary>Использует встроенные названия журналов.</summary>
    public ClientLog(string folder, ClientLogKind kind) : this(folder, kind, ClientProfile.Default) { }

    /// <summary>Собирает путь из проверенных настроек установки и выбранного типа журнала.</summary>
    public ClientLog(string folder, ClientLogKind kind, ClientProfile profile)
    {
        profile.Validate();
        _kind = kind;
        FilePath = Path.Combine(ClientInstallation.LocalFolder(folder), profile.LogDirectory, profile.Journal(kind));
    }

    /// <summary>Добавляет завершённые строки. После замены журнала заново отделяет историю от новых событий.</summary>
    public void Poll()
    {
        try
        {
            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            var created = File.GetCreationTimeUtc(FilePath);
            bool history = !_opened || created != _created || length < _offset || !SamePrefix(stream);
            if (history)
                Reset();
            if (length - _offset > MaxBlock)
            {
                Limited = true;
                _offset = length - MaxBlock;
                stream.Position = _offset - 1;
                _skipFragment = stream.ReadByte() != '\n';
            }
            stream.Position = _offset;
            var block = new byte[(int)(length - _offset)];
            stream.ReadExactly(block);
            var modified = File.GetLastWriteTime(FilePath);
            // Не разбиваем символ UTF-8 на части. Оборванную строку прочитаем после следующей записи.
            int end = Array.LastIndexOf(block, (byte)'\n') + 1;
            long next = _offset + end;
            var anchor = AnchorHash(stream, next);
            int start = 0;
            while (start < end)
            {
                int stop = Array.IndexOf(block, (byte)'\n', start);
                if (!_skipFragment)
                    ReadLine(Encoding.UTF8.GetString(block, start, stop - start).Trim('\r', '\uFEFF'), history);
                start = stop + 1;
                _skipFragment = false;
            }
            _offset = next;
            _anchorHash = anchor;
            _created = created;
            _opened = true;
            Status = LogStatus.Available;
            Updated = modified;
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            Reset();
            Status = LogStatus.Missing;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status = LogStatus.Busy;
        }
    }

    // Проверяем, не заменили ли файл между чтениями при неизменном времени создания.
    private bool SamePrefix(FileStream file) => _offset == 0 || AnchorHash(file, _offset).AsSpan().SequenceEqual(_anchorHash);

    // Замечаем замену журнала даже на дисках, где при замене сохраняется время создания.
    // Между проверками храним только хеш, чтобы в памяти не оставались исходные строки журнала.
    private static byte[] AnchorHash(FileStream file, long offset)
    {
        if (offset == 0) return [];
        Span<byte> bytes = stackalloc byte[(int)Math.Min(offset, 64)];
        file.Position = offset - bytes.Length;
        file.ReadExactly(bytes);
        return SHA256.HashData(bytes);
    }

    // При смене файла сбрасываем и положение чтения, и старые счётчики.
    private void Reset()
    {
        _opened = _skipFragment = Limited = false;
        _offset = 0;
        _anchorHash = [];
        Updated = null;
        HistoryCount = NewCount = Unrecognized = 0;
        _preview.Clear();
    }

    // Относим полную строку к истории или новым событиям после проверки отметки времени.
    private void ReadLine(string text, bool history)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        var stamp = Stamp.Match(text);
        string? message = stamp.Success ? Classify(text[stamp.Length..]) : null;
        if (message == null)
        {
            Unrecognized++;
            return;
        }
        if (history) HistoryCount++;
        else NewCount++;
        if (_preview.Count == MaxPreview)
            _preview.RemoveAt(0);
        _preview.Add(new(stamp.Groups[1].Value, message, history));
    }

    // Сводим известные строки к коротким подписям, исключая подробности исходной записи.
    private string? Classify(string line)
    {
        if (_kind == ClientLogKind.Combat)
        {
            int split = line.IndexOf(',');
            if (split < 1)
                return null;
            return line[..split] switch
            {
                "SPELL_DAMAGE" => "Урон от заклинания", "SWING_DAMAGE" => "Урон в ближнем бою",
                "RANGE_DAMAGE" => "Урон на расстоянии", "SPELL_HEAL" => "Лечение",
                "SPELL_CAST_START" => "Начало заклинания", "SPELL_CAST_SUCCESS" => "Завершение заклинания",
                "SPELL_INTERRUPT" => "Прерывание", "UNIT_DIED" => "Гибель участника",
                "SPELL_AURA_APPLIED" => "Получен эффект", "SPELL_AURA_REMOVED" => "Эффект снят",
                _ => null
            };
        }
        if (line.Contains("LOGIN_STATE_DISCONNECTED", StringComparison.Ordinal)) return "Запись об отключении";
        if (line.Contains("RESPONSE_CONNECTED", StringComparison.Ordinal)) return "Соединение установлено";
        if (line.Contains("COP_LOGIN_CHARACTER", StringComparison.Ordinal)) return "Запись о входе персонажа";
        if (line.Contains("COP_GET_CHARACTERS", StringComparison.Ordinal)) return "Запрос списка персонажей";
        if (line.Contains("COP_AUTHENTICATE", StringComparison.Ordinal)) return "Проверка учётной записи";
        if (line.Contains("COP_CONNECT", StringComparison.Ordinal)) return "Подключение";
        if (line.StartsWith("LOGIN:", StringComparison.Ordinal)) return "Состояние входа";
        return null;
    }
}
