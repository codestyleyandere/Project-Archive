using System.Collections.Immutable;

namespace ArduionoGamepad.Desktop;

// Страница использует только данные ручного симулятора. Выбор А и Б не переключает
// активную ротацию профиля и не затрагивает работающий учебный сеанс.
internal sealed partial class ComparisonWorkspace : StackPanel
{
    private readonly Specialization _profile;
    private readonly CombatSample _current;
    private readonly IRotationPreview _preview;
    private readonly ComparisonStore _store;
    private readonly Action<CombatSample> _back;
    private ComparisonSet _set = ComparisonSet.Empty;
    private ImmutableArray<StepComparison> _rows = [];
    private StepComparison? _temporary;
    private int _left, _right, _index = -1;
    private string? _error;
    private (ComparisonSet Set, int Left, int Step)? _undo;

    // Закреплённая копия находится после обычных ротаций в левом списке.
    private bool Pinned => _left == _profile.Rotations.Length;
    // Для А берём закреплённую версию или выбранную ротацию текущего профиля.
    private Rotation Left => Pinned ? _set.Baseline! : _profile.Rotations[_left];
    // Версия Б всегда относится к существующей ротации библиотеки.
    private Rotation Right => _profile.Rotations[_right];

    /// <summary>Начинает сравнение на текущем ручном состоянии, сохраняя обработчик возврата в симулятор.</summary>
    public ComparisonWorkspace(Specialization profile, CombatSample current, IRotationPreview preview,
        ComparisonStore store, Action<CombatSample> back)
    {
        _profile = profile;
        _current = current;
        _preview = preview;
        _store = store;
        _back = back;
        _right = profile.Selected;
        LoadSet();
    }

    // При ошибке чтения оставляем доступным ручной пример и предупреждаем пользователя.
    private void LoadSet()
    {
        try
        {
            _set = _store.Load(_profile.Character, _profile.Spec);
            _left = _set.Baseline == null ? _profile.Selected : _profile.Rotations.Length;
            if (_set.Baseline == null && _profile.Rotations.Length > 1)
                _right = (_left + 1) % _profile.Rotations.Length;
            _error = null;
            _undo = null;
            _index = -1;
            Evaluate();
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _undo = null;
            Children.Clear();
            Children.Add(Header());
            var retry = Btn("Прочитать заново", LoadSet, Icon.Reset, small: true).Id("compare.reload");
            string reason = "Не удалось открыть Data/comparisons.json. " + ex.Message +
                " Вернитесь к состоянию, чтобы продолжить без сравнения.";
            Children.Add(PanelBox(Icon.Warning, "Набор не открыт",
                Txt(reason, Red, wrap: true).Id("compare.error").Space(14, 14, 14, 14), retry).Space(top: 12));
        }
    }

    // Общие входные данные позволяют сопоставить выбор по шагам, не меняя рабочую библиотеку.
    private void Evaluate()
    {
        _rows = _set.Samples.IsEmpty ? [] : RotationComparison.Run(_preview, Left, Right, _set.Samples);
        _temporary = RotationComparison.Run(_preview, Left, Right, [_current])[0];
        Draw();
    }

    // Сначала сохраняем атомарно. При ошибке текущий список, выделение и отмена не меняются.
    private void Save(ComparisonSet next, int left, int index, bool undo = false)
    {
        try
        {
            _store.Save(_profile.Character, _profile.Spec, next);
            _undo = undo ? null : (_set, _left, _index);
            _set = next;
            _left = left;
            _index = index;
            _error = null;
        }
        catch (Exception ex) when (IsUserError(ex))
        {
            _error = ex.Message;
        }
        Evaluate();
    }

    // Команды возврата и отмены относятся к этой странице.
    private Grid Header()
    {
        var back = Btn("К состоянию", () => _back(_current), Icon.Back, small: true).Id("compare.back");
        var title = Txt("Сравнение ротаций", Ink, 15, true).Space(left: 12);
        var undo = Btn("Отменить", () =>
        {
            if (_undo is { } previous)
                Save(previous.Set, previous.Left, previous.Step, undo: true);
        }, Icon.Reset, "Flat", Blue, true).Id("compare.undo", "Отменить последнее изменение набора");
        undo.IsEnabled = _undo != null;
        return Row((0, back), (-1, title), (0, undo));
    }

    // Пересобираем карточки после изменения выбора, оставляя сохранённые шаги в модели.
    private void Draw()
    {
        Children.Clear();
        Children.Add(Header());
        if (_error != null)
            Children.Add(Row((-1, Txt(_error, Red, 13, true, true).Id("compare.error")),
                (0, Btn("Обновить", LoadSet, Icon.Reset, small: true).Id("compare.reload"))).Space(top: 9));
        Children.Add(Selectors().Space(top: 11));
        var result = _index < 0 ? _temporary! : _rows[_index];
        Children.Add(StatePanel(result.Sample).Space(top: 11));
        Children.Add(Results(result).Space(top: 11));
        if (!_rows.IsEmpty)
            Children.Add(Series().Space(top: 11));
    }

    // Два независимых списка версий и возможность закрепить А до дальнейших правок.
    private Border Selectors()
    {
        string[] names = [.. _profile.Rotations.Select(r => r.Name)];
        string[] choices = _set.Baseline == null ? names : [.. names, $"Копия · {_set.Baseline.Name}"];
        var left = Choice(choices, _left, i => { _left = i; Evaluate(); }).Id("compare.left", "Версия А");
        var right = Choice(names, _right, i => { _right = i; Evaluate(); }).Id("compare.right", "Версия Б");
        var pin = Btn(Pinned ? "Снять копию" : "Закрепить А", () =>
        {
            Save(_set with { Baseline = Pinned ? null : Left },
                Pinned ? _profile.Selected : _profile.Rotations.Length, _index);
        }, Pinned ? Icon.Close : Icon.Copy, small: true).Id("compare.pin");
        pin.ToolTip = Pinned ? "Убрать сохранённую копию из набора сравнения" :
            "Сохранить версию А отдельно. Последующее редактирование её не изменит.";
        var pair = Row((21, Txt("А", Blue, 14, true)), (-1, left), (12, new Border()),
            (21, Txt("Б", Blue, 14, true)), (-1, right), (0, pin.Space(left: 10)));
        string note = Pinned ? "А — сохранённая копия. Б — текущая версия из профиля." :
            "Закрепите А перед редактированием. После правок сравните её с версией Б.";
        return Frame(Stack(pair, Txt(note, Muted, 13, wrap: true).Id("compare.hint").Space(top: 8)),
            "White", LineColor, padding: new Thickness(14, 11, 14, 10));
    }

    // Показываем параметры рассматриваемого шага и явные команды переноса в ручную форму.
    private Border StatePanel(CombatSample sample)
    {
        var labels = new[] { "Текущее состояние" }.Concat(_set.Samples.Select((s, index) =>
            $"Шаг {index + 1} · {s.Target.Label()} · {s.Health}%"));
        var pick = Choice(labels, _index + 1, i => { _index = i - 1; Draw(); })
            .Id("compare.step", "Состояние для разбора");
        var add = Btn("Сохранить шаг", () => Save(_set.Append(_current), _left, _set.Samples.Length),
            Icon.Add, "Primary", small: true).Id("compare.add");
        add.IsEnabled = _set.Samples.Length < ComparisonSet.Limit;
        if (!add.IsEnabled)
            add.ToolTip = "Набор заполнен. Сначала удалите один из сохранённых шагов.";
        var open = Btn("В симулятор", () => _back(sample), Icon.Edit, small: true).Id("compare.open");
        open.ToolTip = "Подставить этот шаг в ручную форму. Сохранённая версия останется без изменений.";
        var remove = Tool("Удалить выбранный шаг", Icon.Delete, () =>
            Save(_set with { Samples = _set.Samples.RemoveAt(_index) }, _left,
                Math.Min(_index, _set.Samples.Length - 2)), Red).Id("compare.remove");
        FrameworkElement buttons = _index < 0 ? add : Inline(open, remove.Space(left: 5));
        var count = Txt($"Сохранено · {_set.Samples.Length}/{ComparisonSet.Limit}", Muted, 13).Id("compare.count");
        var head = Row((-1, pick), (0, buttons.Space(left: 9)), (0, count.Space(left: 12)));
        return Frame(Stack(head, StateDetails(sample).Space(top: 9)), "White", LineColor,
            padding: new Thickness(14, 11, 14, 10));
    }
}
