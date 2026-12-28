using System.Windows.Threading;
using Microsoft.Win32;
using ArduionoGamepad.Core.Host;

namespace ArduionoGamepad.Desktop;

// Проверка установки, окна и локального журнала. Таймер включается по кнопке и останавливается при уходе.

internal sealed class ClientPanel : StackPanel
{
    private readonly ClientObserver _source;
    private readonly DispatcherTimer _timer = new();
    private readonly TextBlock _folder = Txt("", Ink, 14, true).Id("client.folder");
    private readonly TextBlock _activity = Txt("", Muted, 13).Id("client.activity");
    private readonly TextBlock _version = Txt("", Ink, 14, true).Id("client.version");
    private readonly TextBlock _window = Txt("", Ink, 14, true).Id("client.window");
    private readonly TextBlock _file = Txt("", Ink, 14, true).Id("client.file");
    private readonly TextBlock _warning = Txt("", Amber, 13, wrap: true).Id("client.warning");
    private readonly TextBlock _counts = Txt("", Muted, 13).Id("client.counts");
    private readonly TextBlock _note = Txt("", Muted, 13, wrap: true).Id("client.note");
    private readonly StackPanel _lines = Stack().Id("client.events");
    private readonly ScrollViewer _scroll;
    private readonly Button _watch;
    private readonly Button _stop;
    private ClientEvent[] _previous = [];

    /// <summary>
    /// Связывает индикаторы с источником данных и подготавливает таймер без автоматического запуска наблюдения.
    /// </summary>
    public ClientPanel(ClientObserver source)
    {
        _source = source;
        _source.Load();
        _timer.Interval = TimeSpan.FromSeconds(source.Profile.RefreshSeconds);
        _timer.Tick += (_, _) => Refresh();
        this.Id("client.panel");
        var browse = Btn("Выбрать папку", PickFolder, Icon.Import).Id("client.browse");
        var kind = Choice(["Подключение", "Боевой журнал"], (int)_source.Kind,
            index => ChangeSource(_source.Folder, (ClientLogKind)index)).Id("client.kind", "Вид журнала");
        kind.Height = 37;
        var check = Btn("Проверить", Refresh, Icon.Reset).Id("client.check");
        _watch = Btn("Наблюдать", () =>
        {
            _timer.Start();
            Refresh();
        }, Icon.Play, "Primary").Id("client.watch");
        _stop = Btn("Остановить", Stop, Icon.Stop).Id("client.stop");
        _watch.MinWidth = _stop.MinWidth = 128;
        var controls = Stack(
            Row((88, Txt("Папка игры", Muted)), (-1, _folder.Space(right: 10)), (0, browse)),
            Row((88, Txt("Журнал", Muted)), (-1, kind), (0, check.Space(left: 10)),
                (0, _watch.Space(left: 10)), (0, _stop.Space(left: 10))).Space(top: 10));
        var status = Stack(
            Status("Версия клиента", _version), Divider(),
            Status("Окно WoW", _window), Divider(),
            Status("Файл журнала", _file));
        var help = Txt("Наличие окна и записи в журнале не подтверждают вход персонажа в мир.",
            Muted, 13, wrap: true);
        _window.ToolTip = $"Проверяется точный заголовок окна «{source.Profile.WindowTitle}».";
        Children.Add(PanelBox(Icon.Display, "Проверка установки", Stack(
            controls.Space(14, 12, 14, 12), Divider(), status.Space(14, 0, 14), Divider(),
            _warning.Space(14, 9, 14), help.Space(14, 9, 14, 10)), _activity));

        _scroll = Scroll(_lines.Space(14, 9, 14, 9));
        _scroll.MaxHeight = 164;
        Children.Add(PanelBox(Icon.Journal, "События · только чтение",
            Stack(_scroll, Divider(), _note.Space(14, 9, 14, 10)), _counts).Space(top: 14));
        RenderState();
    }

    // Выравниваем подпись проверки и её текущее значение в одной строке.
    private static Grid Status(string label, TextBlock value)
    {
        value.TextAlignment = TextAlignment.Right;
        var row = Row((0, Txt(label, "#51647A").Space(right: 12)), (-1, value));
        row.MinHeight = 37;
        return row;
    }

    // Если пользователь отменил выбор, действующий источник остаётся прежним.
    private void PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = $"Папка игры с файлом WoW и каталогом {_source.Profile.LogDirectory}" };
        if (_source.Folder is { } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            ChangeSource(dialog.FolderName, _source.Kind);
    }

    // При смене папки или вида журнала останавливаем старый таймер до проверки нового источника.
    internal void ChangeSource(string? folder, ClientLogKind kind)
    {
        _timer.Stop();
        _source.Select(folder, kind);
        Refresh();
    }

    // Сначала собираем результаты, затем обновляем зависимые поля вместе.
    private void Refresh()
    {
        _source.Check();
        RenderState();
    }

    /// <summary>
    /// Отключает последующие обновления. Уже показанные значения сохраняются с указанием времени проверки.
    /// </summary>
    public void Stop()
    {
        _timer.Stop();
        RenderActivity();
    }

    // Разделяем разовую проверку и продолжающееся наблюдение по тексту статуса и доступным командам.
    private void RenderActivity()
    {
        bool active = _timer.IsEnabled;
        _watch.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        _stop.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        _activity.Text = active ? $"Наблюдение каждые {_source.Profile.RefreshSeconds} с · {_source.CheckedAt:HH:mm:ss}"
            : _source.CheckedAt is { } time ? $"Проверено в {time:HH:mm:ss}" : "Ожидает проверки";
        _activity.Foreground = Paint(active ? Green : Muted);
    }

    // Раздельно показываем проверку версии, наличие окна и доступность журнала.
    private void RenderState()
    {
        RenderActivity();
        _folder.Text = _source.Folder ?? "Папка не выбрана";
        _folder.ToolTip = _folder.Text;
        var install = _source.Installation;
        string? mismatch = install != null && install.Version != _source.Profile.ExpectedVersion
            ? $"Профиль «{_source.Profile.Name}» рассчитан на {_source.Profile.ExpectedVersion}. Проверьте версию."
            : null;
        _warning.Text = string.Join(" ", new[] { _source.ProfileWarning, mismatch, _source.Warning, _source.Error }
            .Where(t => t != null));
        _warning.Visibility = _warning.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        _version.Text = install != null ? $"{install.Version}  ·  {install.FileName}"
            : _source.Folder == null ? "Выберите папку игры"
            : _source.CheckedAt == null ? "Нет данных" : "Файл WoW не найден";
        _version.Foreground = Paint(install != null ? Ink : Muted);
        _window.Text = _source.Window switch
        {
            WindowPresence.Visible => "Окно открыто",
            WindowPresence.Minimized => "Окно свёрнуто",
            WindowPresence.Missing => "Окно не найдено",
            _ => "Нет данных"
        };
        _window.Foreground = Paint(_source.Window is WindowPresence.Visible or WindowPresence.Minimized ? Green : Muted);
        var log = _source.Log;
        string name = _source.Profile.Journal(_source.Kind);
        _file.Text = log?.Status switch
        {
            LogStatus.Available => $"{name}  ·  изменён {log.Updated:dd.MM.yyyy HH:mm:ss}",
            LogStatus.Missing => $"{name}  ·  файл отсутствует",
            LogStatus.Busy => $"{name}  ·  нет доступа",
            _ => $"{name}  ·  нет данных"
        };
        _file.ToolTip = log?.FilePath;
        _file.Foreground = Paint(log?.Status switch { LogStatus.Available => Ink, LogStatus.Busy => Amber, _ => Muted });
        _counts.Text = log is { Status: LogStatus.Available or LogStatus.Busy }
            ? $"История · {log.HistoryCount}     Новые · {log.NewCount}     Пропущено · {log.Unrecognized}" : "";
        _note.Text = log?.Status switch
        {
            LogStatus.Busy => "Файл занят или закрыт для чтения. Сохранён последний доступный список.",
            LogStatus.Missing => $"При наблюдении программа проверит, появился ли файл в папке {_source.Profile.LogDirectory}.",
            LogStatus.Available when log.Limited => "Прочитан последний блок до 64 КиБ. В списке до 40 последних событий.",
            LogStatus.Available => "Новые события отмечаются после первой проверки. В списке до 40 последних событий.",
            _ => "Наблюдение останавливается при выходе с этой вкладки. Игра остаётся без изменений."
        };
        RenderEvents(log);
    }

    // Обновляем последние строки с явным отличием первоначальной истории от новых записей.
    private void RenderEvents(ClientLog? log)
    {
        if (log is not { Events.Count: > 0 })
        {
            _previous = [];
            _lines.Children.Clear();
            var hint = log?.Status switch
            {
                LogStatus.Missing => "Журнал не найден. Проверьте папку игры и выбранный вид журнала.",
                LogStatus.Busy => "Журнал пока недоступен.",
                LogStatus.Available => "В журнале нет завершённых записей известных типов.",
                _ when _source.Folder == null => "Выберите папку игры. Проверить окно можно и без неё.",
                _ when _source.Error != null => "Журнал недоступен.",
                _ => "Нажмите «Проверить» для разового чтения или «Наблюдать» для обновлений."
            };
            _lines.Children.Add(Txt(hint, Muted, 14, wrap: true).Space(top: 9, bottom: 9));
            return;
        }
        if (_previous.SequenceEqual(log.Events)) return;
        bool follow = _previous.Length == 0 || _scroll.ScrollableHeight - _scroll.VerticalOffset < 2;
        _previous = log.Events.ToArray();
        _lines.Children.Clear();
        foreach (var entry in _previous)
        {
            var tag = Txt(entry.History ? "История" : "Новое", entry.History ? Muted : Blue, 13);
            var line = Row((190, Txt(entry.Stamp, Muted, 13)),
                (-1, Txt(entry.Message, entry.History ? Ink : Blue, 13, !entry.History, true)), (0, tag.Space(left: 8)));
            line.MinHeight = 23;
            TextBlock.SetFontFamily(line, new FontFamily("Consolas"));
            _lines.Children.Add(line);
        }
        if (follow) _scroll.ScrollToEnd();
    }
}
