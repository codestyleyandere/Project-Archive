using Microsoft.Win32;
using ArduionoGamepad.Core.Diagnostics;

namespace ArduionoGamepad.Desktop;

/// <summary>Выбор независимого источника. При смене страницы таймер чтения журнала останавливается.</summary>
internal sealed class ClientWorkspace : StackPanel
{
    private readonly ClientPanel _logs;
    private readonly SnapshotPanel _snapshot;
    private readonly ContentControl _navigation = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly Border _current = new();

    /// <summary>Создаёт две локальные страницы, использующие общий профиль установки.</summary>
    public ClientWorkspace(ClientObserver observer)
    {
        _logs = new ClientPanel(observer);
        _snapshot = new SnapshotPanel(observer.Profile);
        Children.Add(_navigation.Space(bottom: 12));
        Children.Add(_current);
        Select(false);
    }

    // При переключении прекращаем наблюдение и очищаем прежнюю строку снимка.
    private void Select(bool character)
    {
        Stop();
        _navigation.Content = Switches(
            [("client.logs", "Установка и журналы"), ("client.character", "Персонаж")], character ? 1 : 0,
            index => Select(index == 1), "Локальные данные");
        _current.Child = character ? _snapshot : _logs;
    }

    /// <summary>Завершает обновление журнала и убирает ручные сведения с экрана при выходе.</summary>
    public void Stop()
    {
        _logs.Stop();
        _snapshot.Clear();
    }
}

/// <summary>Страница ручного импорта. Изменение строки сразу убирает предыдущий результат.</summary>
internal sealed class SnapshotPanel : StackPanel
{
    private readonly ClientProfile _profile;
    private readonly TextBox _input = Input("", CharacterSnapshot.MaxBytes + 1).Id("snapshot.input");
    private readonly Border _result = new();
    private readonly Button _show;

    /// <summary>Подготавливает форму ручного примера, ввода строки и выбора локального файла.</summary>
    public SnapshotPanel(ClientProfile profile)
    {
        _profile = profile;
        _show = Btn("Показать", () => Read(() => CharacterSnapshot.Parse(_input.Text), "Вставленная строка"),
            Icon.Arrow, "Primary").Id("snapshot.show");
        var browse = Btn("Открыть файл", PickFile, Icon.Import).Id("snapshot.open");
        var example = Btn("Пример", () => { _input.Clear(); Read(CharacterSnapshot.Example, "Пример"); },
            Icon.Trial).Id("snapshot.example");
        var reset = Btn("Очистить", Clear, style: "Flat", color: Blue, small: true).Id("snapshot.clear");
        _input.IsUndoEnabled = false;
        _input.TextChanged += (_, _) => ResetResult();
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _show.IsEnabled)
            {
                Read(() => CharacterSnapshot.Parse(_input.Text), "Вставленная строка");
                e.Handled = true;
            }
        };
        Children.Add(PanelBox(Icon.Person, "Снимок персонажа", Stack(
            Txt("Вне боя введите /agp в игре. Скопируйте строку из окна аддона и вставьте её сюда.",
                Ink, 14, wrap: true),
            Row((-1, Field("Строка AGP1", _input)), (0, _show.Space(10, 22))),
            Inline(browse, example.Space(left: 8)).Space(top: 12)
        ).Space(14, 12, 14, 14), reset));
        Children.Add(_result.Space(top: 14));
        ResetResult();
    }

    // После изменения текста нельзя оставлять на экране устаревшие результаты.
    private void ResetResult()
    {
        _show.IsEnabled = !string.IsNullOrWhiteSpace(_input.Text);
        _result.Child = PanelBox(Icon.Journal, "Как получить данные", Stack(
            Txt("1. Аддон находится в AddOns рядом с программой. Если клиент поддерживает дополнения, скопируйте папку ArduionoGamepad из AddOns в Interface/AddOns игры.", wrap: true),
            Txt("2. После обычного запуска игры используйте /agp. Перезагружать интерфейс для копирования строки не нужно.", wrap: true).Space(top: 9),
            Txt("3. Для просмотра сохранённого снимка выберите ArduionoGamepad.lua персонажа из SavedVariables после выхода из игры.", wrap: true).Space(top: 9),
            Txt("Снимок очищается при уходе с этой страницы. Чтобы посмотреть интерфейс без игры, нажмите «Пример».",
                Muted, 13, wrap: true).Space(top: 12)).Space(14, 12, 14, 14));
    }

    // Очищаем личные данные снимка, не меняя выбранную установку.
    internal void Clear()
    {
        _input.Clear();
        ResetResult();
    }

    // Принимаем путь только после подтверждения в стандартном диалоге Windows.
    private void PickFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Снимок из SavedVariables или текстовый файл",
            Filter = "Снимок персонажа|ArduionoGamepad.lua;*.txt",
            CheckFileExists = true, Multiselect = false, AddToRecent = false
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) OpenFile(dialog.FileName);
    }

    // Чтение отделено от диалога для проверки настоящего файла во временной папке.
    internal void OpenFile(string path)
    {
        Clear();
        Read(() => CharacterSnapshot.FromFile(path), "Выбранный файл");
    }

    // Выполняем переданный способ загрузки и показываем либо результат, либо понятное сообщение на странице.
    private void Read(Func<CharacterSnapshot> load, string source)
    {
        try
        {
            var snapshot = load();
            _result.Child = Summary(snapshot, snapshot.IsExample ? "Демо · пример" : source);
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            string detail = ex is InvalidDataException ? ex.Message : "Проверьте, что файл существует и доступен для чтения.";
            _result.Child = Frame(Row((0, Glyph(Icon.Warning, Amber).Space(right: 10)),
                (-1, Txt(detail, Amber, wrap: true).Id("snapshot.error"))),
                "#FFF9EB", "#E7D5AF", padding: new Thickness(14, 12, 14, 12));
        }
    }

    // Выводим данные на момент снимка, включая время и явную пометку встроенного примера.
    private Border Summary(CharacterSnapshot s, string source)
    {
        static Grid Line(string label, string value, string key)
        {
            var text = Txt(value, Ink, 14, true, true).Id("snapshot." + key);
            text.TextAlignment = TextAlignment.Right;
            return Row((150, Txt(label, Muted)), (-1, text)).Space(14, 9, 14, 9);
        }

        string resource = s.PowerType switch
        {
            "MANA" => "Мана", "ENERGY" => "Энергия", "RAGE" => "Ярость", "FOCUS" => "Концентрация",
            "RUNIC_POWER" => "Сила рун", "—" => "Ресурс", _ => s.PowerType
        };
        string time = s.CapturedAt.ToLocalTime().ToString("dd.MM.yyyy  HH:mm:ss");
        var rows = Stack(
            Line("Персонаж", $"{s.Character}  ·  {s.Level} ур.", "name"), Divider(),
            Line("Специализация", $"{s.Class}  ·  {s.Specialization}", "spec"), Divider(),
            Line("Локация", s.Zone, "zone"), Divider(),
            Line("Здоровье", $"{s.Health} из {s.MaxHealth}  ·  {100d * s.Health / s.MaxHealth:0.#}%", "health"), Divider(),
            Line("Ресурс", s.MaxPower == 0 ? "Нет данных" : $"{resource}  ·  {s.Power} из {s.MaxPower}", "power"), Divider(),
            Line("Версия клиента", s.Build, "build"), Divider(),
            Line("Время снимка", time, "time"), Divider());
        if (s.Build != _profile.ExpectedVersion)
            rows.Children.Add(Txt($"Для сравнения в профиле указана версия {_profile.ExpectedVersion}.",
                Amber, 13, wrap: true).Space(14, 10, 14));
        if (s.CapturedAt > DateTimeOffset.UtcNow.AddMinutes(5))
            rows.Children.Add(Txt("Время снимка опережает часы компьютера. Проверьте дату.", Amber, 13, wrap: true)
                .Space(14, 10, 14));
        rows.Children.Add(Txt("Данные на момент вызова /agp. Автообновление отключено. Ротации и тренировки используют свои примеры.",
            Muted, 13, wrap: true).Space(14, 10, 14, 12));
        return PanelBox(Icon.Person, "Данные на момент снимка", rows,
            Txt(source, s.IsExample ? Amber : Blue, 13, true).Id("snapshot.source"));
    }
}
