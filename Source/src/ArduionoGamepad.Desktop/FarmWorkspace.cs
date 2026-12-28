using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Model.Farming;
using Microsoft.Win32;

namespace ArduionoGamepad.Desktop;

/// <summary>
/// Одна встроенная страница для всех видов фарма. Слева от кнопки записи всегда новые данные.
/// Нижние команды работают только с выделенной копией. Импорт и загрузка разделены.
/// </summary>
internal sealed class FarmWorkspace : StackPanel
{
    /// <summary>Локальное состояние подтверждения. При обычном выборе редактирование выключено.</summary>
    private enum Edit { None, Rename, Replace, Delete }
    private readonly string _title, _owner;
    private readonly Func<FarmPresetStore> _open;
    private readonly Func<FarmSetup> _capture;
    private readonly Action<FarmPreset> _apply;
    private readonly Action _back;
    private FarmPresetStore? _store;
    private FarmSetup? _current;
    private FarmPreset? _selected;
    private string _newName = "", _rename = "", _unavailable = "";
    private Edit _edit;
    private TextBlock _status = null!;

    // Получаем только текущий вид записи и действия родительской страницы. Имена файлов определяет хранилище.
    internal FarmWorkspace(string title, string owner, Func<FarmPresetStore> open, Func<FarmSetup> capture,
        Action<FarmPreset> apply, Action back)
    {
        _title = title;
        _owner = owner;
        _open = open;
        _capture = capture;
        _apply = apply;
        _back = back;
        this.Id("farm.page");
        Read();
    }

    /// <summary>Библиотека доступна и при пустом списке путей. Путь можно вернуть из сохранённой копии.</summary>
    private void Read()
    {
        _edit = Edit.None;
        _selected = null;
        _current = null;
        _store = null;
        try { _current = _capture(); }
        catch (Exception error) when (IsUserError(error)) { _unavailable = error.Message; }
        try
        {
            _store = _open();
            var items = _store.Items;
            _selected = items.FirstOrDefault(p => p.Settings.Matches(_current)) ?? items.FirstOrDefault();
            Render();
        }
        catch (Exception error) when (IsUserError(error))
        {
            Render();
            Tell(error.Message, true);
        }
    }

    /// <summary>Ошибки файлов показываем рядом с кнопками. Введённое имя и выбор остаются на месте.</summary>
    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) when (IsUserError(error)) { Tell(error.Message, true); }
    }

    // Возвращаем сообщение в видимую часть страницы, в том числе при небольшой высоте окна.
    private void Tell(string message, bool error = false)
    {
        _status.Text = message;
        _status.Foreground = Paint(error ? Red : Green);
        _status.Visibility = Visibility.Visible;
        _status.BringIntoView();
    }

    // При восстановлении после ошибки оставляем доступными возврат и повторное чтение.
    private void Render()
    {
        Children.Clear();
        var back = Btn("К занятию", _back, Icon.Back, small: true).Id("farm.close");
        var heading = Txt("Профили · " + _title, Ink, 15, true, true).Id("farm.activity");
        Children.Add(Row((-1, heading), (0, back.Space(left: 8))));
        Children.Add(Txt(_owner, Muted, 13, wrap: true).Id("farm.owner").Space(top: 4));
        _status = Txt("", Green, 13, true, true).Id("farm.status").Space(top: 8);
        _status.Visibility = Visibility.Collapsed;
        Children.Add(_status);
        if (_store == null)
        {
            var retry = Btn("Перечитать", Read, Icon.Reset, small: true).Id("farm.retry");
            Children.Add(PanelBox(Icon.Warning, "Не удалось открыть библиотеку",
                Txt("Проверьте farm-profiles.json в папке Data. Данные остались на диске.", Muted, wrap: true)
                    .Space(14, 12, 14, 12), retry).Space(top: 12));
            return;
        }
        Children.Add(RecordBox().Space(top: 12));
        Children.Add(LibraryBox().Space(top: 12));
        Children.Add(Txt("Импорт добавляет копию в список. Загрузка меняет параметры без запуска сеанса. " +
            "Ротации переносятся отдельно.", Muted, 13, wrap: true).Space(top: 10));
    }

    /// <summary>Запись создаёт новый профиль. Чтобы заменить существующий, требуется отдельное подтверждение.</summary>
    private Border RecordBox()
    {
        var body = Stack();
        if (_current == null)
            body.Children.Add(Txt(_unavailable, Amber, 13, wrap: true).Id("farm.unavailable"));
        else
        {
            var name = Input(_newName, 64).Id("farm.name", "Название нового профиля");
            name.TextChanged += (_, _) => _newName = name.Text;
            var save = Btn("Сохранить как", () => Try(() =>
            {
                var saved = _store!.SaveAs(name.Text, _current);
                _newName = "";
                Select(saved, $"Профиль «{saved.Name}» сохранён.");
            }), Icon.Add, "Primary", small: true).Id("farm.save");
            name.IsEnabled = save.IsEnabled = _edit == Edit.None;
            body.Children.Add(Txt(FarmSummary.Describe(_current), Ink, 13, wrap: true).Id("farm.current"));
            body.Children.Add(Row((0, Txt("Новое имя", Muted, 13).Space(right: 10)), (-1, name),
                (0, save.Space(left: 10))).Space(top: 10));
        }
        return PanelBox(Icon.Edit, "Текущие параметры", body.Space(14, 12, 14, 12));
    }

    /// <summary>Переключение в списке меняет только предпросмотр. Реальные параметры меняет «Загрузить».</summary>
    private Border LibraryBox()
    {
        var items = _store!.Items;
        var import = Btn("Импорт", () => Try(ChooseImport), Icon.Import, "Flat", Blue, true).Id("farm.import");
        var export = Btn("Экспорт", () => Try(ChooseExport), Icon.Export, "Flat", Blue, true).Id("farm.export");
        import.IsEnabled = _edit == Edit.None;
        export.IsEnabled = _selected != null && import.IsEnabled;
        var body = Stack();
        if (_selected is not { } selected)
            body.Children.Add(Txt("Здесь пока нет профилей. Сохраните текущие параметры или выберите «Импорт».",
                Muted, 13, wrap: true).Id("farm.empty"));
        else
        {
            var list = Choice(items.Select(p => p.Name), items.IndexOf(selected),
                i => Select(items[i])).Id("farm.list", "Сохранённые профили");
            var load = Btn("Загрузить", () => Try(() => _apply(selected)), Icon.Check, "Primary", small: true).Id("farm.load");
            list.IsEnabled = load.IsEnabled = _edit == Edit.None;
            body.Children.Add(Row((-1, list), (0, load.Space(left: 10))));
            body.Children.Add(Txt(FarmSummary.Describe(selected.Settings), Muted, 13, wrap: true)
                .Id("farm.preview").Space(top: 8));
            body.Children.Add((_edit == Edit.None ? Commands() : Confirmation(selected)).Space(top: 10));
        }
        return PanelBox(Icon.Group, $"Сохранённые профили · {items.Length}", body.Space(14, 12, 14, 12),
            Inline(import, export.Space(left: 4)));
    }

    // Закрываем подтверждение и меняем выделенную копию. Загружать её в занятие пока не требуется.
    private void Select(FarmPreset? selected, string? message = null)
    {
        _selected = selected;
        _edit = Edit.None;
        Render();
        if (message != null) Tell(message);
    }

    // Замена доступна, только если можно прочитать действующие параметры.
    private FrameworkElement Commands()
    {
        var rename = Btn("Переименовать", () => Begin(Edit.Rename), Icon.Edit, small: true).Id("farm.rename");
        var update = Btn("Обновить", () => Begin(Edit.Replace), Icon.Reset, small: true).Id("farm.update");
        update.IsEnabled = _current != null;
        update.ToolTip = "Записать текущие параметры вместо выбранной копии";
        var remove = Btn("Удалить", () => Begin(Edit.Delete), Icon.Delete, "Flat", Red, true).Id("farm.delete");
        return Row((0, rename), (0, update.Space(left: 8)), (-1, new Border()), (0, remove));
    }

    // Перед редактированием сохраняем название выбранной записи в отдельном поле.
    private void Begin(Edit edit)
    {
        _edit = edit;
        _rename = _selected!.Name;
        Render();
    }

    /// <summary>Ни удаление, ни замена не выполняются по первому нажатию.</summary>
    private FrameworkElement Confirmation(FarmPreset selected)
    {
        var cancel = Btn("Отмена", () => Select(selected), small: true).Id("farm.cancel");
        var confirm = Btn(_edit switch
        {
            Edit.Rename => "Сохранить", Edit.Replace => "Заменить", _ => "Удалить"
        }, () => Try(() => Confirm(selected)), color: _edit == Edit.Delete ? Red : Blue, small: true).Id("farm.confirm");
        var buttons = Inline(confirm, cancel.Space(left: 8));
        if (_edit == Edit.Rename)
        {
            var input = Input(_rename, 64).Id("farm.newName", "Новое название профиля");
            input.TextChanged += (_, _) => _rename = input.Text;
            input.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
            return Row((-1, input), (0, buttons.Space(left: 8)));
        }
        var question = _edit == Edit.Delete
            ? $"Удалить «{selected.Name}» из списка? Настройки занятия и маршруты останутся."
            : $"Заменить «{selected.Name}» текущими параметрами?";
        return Row((-1, Txt(question, Ink, 13, wrap: true)), (0, buttons.Space(left: 8)));
    }

    // Меняем библиотеку лишь по явному подтверждению конкретной операции.
    private void Confirm(FarmPreset selected)
    {
        switch (_edit)
        {
            case Edit.Rename:
                var renamed = _store!.Rename(selected.Name, _rename);
                Select(renamed, $"Новое название · {renamed.Name}");
                break;
            case Edit.Replace:
                Select(_store!.Update(selected.Name, _current!), $"Профиль «{selected.Name}» обновлён.");
                break;
            case Edit.Delete:
                _store!.Delete(selected.Name);
                Select(_store.Items.FirstOrDefault(), $"Профиль «{selected.Name}» удалён.");
                break;
        }
    }

    // Вынесены отдельно от системных диалогов, чтобы тестировать настоящее чтение и запись без второго окна.
    internal void ImportFile(string path) => Try(() =>
    {
        var added = _store!.Import(path);
        Select(added, $"Добавлен «{added.Name}». Чтобы применить параметры, нажмите «Загрузить».");
    });

    // Пишем только выделенную запись. Разрешение на замену существующего файла даёт системный диалог.
    internal void ExportFile(string path, bool overwrite = false) => Try(() =>
    {
        if (_selected == null) throw new InvalidDataException("Сначала выберите профиль.");
        _store!.Export(_selected.Name, path, overwrite);
        Tell($"Профиль выгружен в {Path.GetFileName(path)}");
    });

    private const string Filter = "Профиль фарма (*.farm.json)|*.farm.json";

    // Отмена выбора файла оставляет список и текущие параметры как были.
    private void ChooseImport()
    {
        var open = new OpenFileDialog
        {
            Title = "Импорт профиля фарма", Filter = Filter + "|Файлы JSON (*.json)|*.json",
            RestoreDirectory = true, Multiselect = false
        };
        if (open.ShowDialog(Window.GetWindow(this)) == true)
            ImportFile(open.FileName);
    }

    // Подставляем допустимое для Windows имя файла. Название самого профиля не сокращаем.
    private void ChooseExport()
    {
        if (_selected == null) return;
        string name = string.Concat(_selected.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var save = new SaveFileDialog
        {
            Title = "Экспорт профиля фарма", DefaultExt = ".farm.json", AddExtension = true,
            Filter = Filter, OverwritePrompt = true, RestoreDirectory = true,
            FileName = $"Профиль - {name}.farm.json"
        };
        if (save.ShowDialog(Window.GetWindow(this)) == true)
            ExportFile(save.FileName, overwrite: true);
    }
}
