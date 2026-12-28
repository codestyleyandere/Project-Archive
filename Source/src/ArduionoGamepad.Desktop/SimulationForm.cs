using System.Globalization;

namespace ArduionoGamepad.Desktop;

// Собирает ручное состояние из полей. Доступные эффекты и способности зависят от правил выбранной ротации.

internal sealed class SimulationForm : StackPanel
{
    private readonly Dictionary<Metric, TextBox> _inputs = [];
    private readonly Dictionary<string, CheckBox> _abilities = [];
    private readonly Dictionary<EffectId, (CheckBox Present, TextBox Stacks, TextBox Seconds)> _effects = [];
    private readonly ComboBox _target;
    private readonly CheckBox _combat;
    private readonly CheckBox _attacked;
    private readonly CheckBox _interruptible;
    private readonly CombatSample _initial;

    /// <summary>Сигнал для пересчёта объяснений после правки ручного состояния.</summary>
    public event Action? Changed;

    /// <summary>Подготавливает общие показатели и поля эффектов, используемые именно этой ротацией.</summary>
    public SimulationForm(Rotation rotation, CombatSample sample, Button? compare = null)
    {
        _initial = sample;
        _target = Choice(Enum.GetValues<TargetKind>().Select(kind => kind.Label()), (int)sample.Target)
            .Id("sample.target", "Тип цели");
        _combat = Flag("В бою", sample.InCombat, "sample.combat");
        _attacked = Flag("На меня напали", sample.Attacked, "sample.attacked");
        _interruptible = Flag("Цель произносит прерываемое заклинание", sample.Interruptible, "sample.interruptible");

        var form = Stack(
            Pair(Numeric(Metric.PlayerHealth, "Моё здоровье, %", sample.Health),
                Numeric(Metric.TargetHealth, "Здоровье цели, %", sample.TargetHealth)),
            Pair(Numeric(Metric.Primary, "Основной ресурс, %", sample.Primary),
                Numeric(Metric.Secondary, "Доп. ресурс, ед.", sample.Secondary)),
            Pair(Numeric(Metric.AllyHealth, "Здоровье союзника, %", sample.AllyHealth),
                Numeric(Metric.Enemies, "Число противников", sample.Enemies)),
            Pair(Field("Тип цели", _target), Numeric(Metric.Distance, "Расстояние до цели, м", sample.Distance)),
            Inline(_combat, _attacked.Space(left: 22)).Space(top: 4), _interruptible.Space(top: 10));
        Children.Add(PanelBox(Icon.Person, "Тестовое состояние", form.Space(14, 10, 14, 14), compare));
        SampleFields fields = SampleFields.For(rotation);
        if (fields.Abilities.Length != 0)
        {
            var flags = new WrapPanel();
            foreach (string ability in fields.Abilities)
            {
                var ready = Flag(ability, sample.Ready(ability), "available." + ability);
                ready.Content = Txt(ability, wrap: true);
                ready.MaxWidth = 310;
                flags.Children.Add(ready.Space(right: 15, bottom: 9));
                _abilities.Add(ability, ready);
            }
            Children.Add(PanelBox(Icon.Key, "Доступные способности", flags.Space(14, 11, 8, 3)).Space(top: 14));
        }
        if (!fields.Effects.IsEmpty)
        {
            var effects = Stack().Space(14, 0, 14, 0);
            foreach (var id in fields.Effects)
            {
                if (effects.Children.Count > 0)
                    effects.Children.Add(Divider());
                effects.Children.Add(EffectRow(id, sample.Effect(id)));
            }
            Children.Add(PanelBox(Icon.Target, "Баффы и дебаффы", effects).Space(top: 14));
        }
        _target.SelectionChanged += (_, _) =>
        {
            TargetChanged();
            Changed?.Invoke();
        };
        TargetChanged();
    }

    // Согласуем доступность полей с текущим типом цели.
    private void TargetChanged()
    {
        bool selected = _target.SelectedIndex != (int)TargetKind.None;
        _inputs[Metric.TargetHealth].IsEnabled = selected;
        _inputs[Metric.Distance].IsEnabled = selected;
        _interruptible.IsEnabled = selected;
        foreach (var (id, row) in _effects)
        {
            if (id.Unit != Unit.Target)
                continue;
            row.Present.IsEnabled = selected;
            row.Stacks.IsEnabled = row.Seconds.IsEnabled = selected && row.Present.IsChecked == true;
        }
    }

    // Располагаем связанные показатели на одной строке.
    private static Grid Pair(FrameworkElement left, FrameworkElement right) =>
        Row((-1, left), (12, new Border()), (-1, right)).Space(bottom: 8);

    // Единицы и формат поля берём из того же описания, что и в редакторе условий.
    private StackPanel Numeric(Metric metric, string label, decimal value)
    {
        var input = Value(value).Id("sample." + metric);
        _inputs.Add(metric, input);
        return Field(label, input);
    }

    // При изменении числа уведомляем страницу о необходимости обновить результат.
    private TextBox Value(decimal value)
    {
        var input = Input(value.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")), 9);
        input.TextChanged += (_, _) => Changed?.Invoke();
        return input;
    }

    // Подключаем флажок к тому же пересчёту, что и числовые поля.
    private CheckBox Flag(string name, bool value, string id)
    {
        var check = Check(name, value, _ => Changed?.Invoke()).Id(id, name);
        return check;
    }

    // Для одного эффекта связываем присутствие, число наложений и время действия.
    private FrameworkElement EffectRow(EffectId id, SampleEffect? effect)
    {
        string prefix = $"effect.{_effects.Count}";
        string type = id.Debuff ? "Дебафф" : "Бафф";
        var present = Check(id.Name, effect != null).Id(prefix + ".present", $"{type} {id.Name} · {id.Unit.Label()}");
        present.Content = Txt(id.Name, strong: true, wrap: true);
        var stacks = Value(effect?.Stacks ?? 1).Id(prefix + ".stacks");
        var seconds = Value(effect?.Seconds ?? 10).Id(prefix + ".seconds");
        stacks.IsEnabled = seconds.IsEnabled = effect != null;
        present.Click += (_, _) =>
        {
            stacks.IsEnabled = seconds.IsEnabled = present.IsChecked == true;
            Changed?.Invoke();
        };
        _effects.Add(id, (present, stacks, seconds));
        var label = Stack(Txt(type + " · " + id.Unit.Label(), Muted, 13), present.Space(top: 8));
        return Row((-1, label.Space(right: 10)), (68, Field("Стаки", stacks)),
            (104, Field("Остаток, с", seconds).Space(left: 8))).Space(top: 10, bottom: 10);
    }

    /// <summary>Читает только согласованные значения. При явной проверке можно перевести фокус на ошибку.</summary>
    public CombatSample Read(bool focus)
    {
        int Integer(Metric metric) => (int)EditDialog.Number(_inputs[metric], metric, focus: focus);
        var target = (TargetKind)_target.SelectedIndex;
        var sample = _initial with
        {
            Health = Integer(Metric.PlayerHealth),
            TargetHealth = target == TargetKind.None ? _initial.TargetHealth : Integer(Metric.TargetHealth),
            Primary = Integer(Metric.Primary),
            Secondary = Integer(Metric.Secondary),
            AllyHealth = Integer(Metric.AllyHealth),
            Enemies = Integer(Metric.Enemies),
            Target = target,
            Distance = target == TargetKind.None ? _initial.Distance :
                EditDialog.Number(_inputs[Metric.Distance], Metric.Distance, focus: focus),
            InCombat = _combat.IsChecked == true,
            Attacked = _attacked.IsChecked == true,
            Interruptible = _interruptible.IsChecked == true
        };
        foreach (var (ability, flag) in _abilities)
            sample = sample.WithAbility(ability, flag.IsChecked == true);
        foreach (var (id, row) in _effects)
        {
            if (!row.Present.IsEnabled)
                continue;
            SampleEffect? effect = null;
            if (row.Present.IsChecked == true)
            {
                int stacks = (int)EditDialog.Number(row.Stacks, Metric.BuffStacks, 1, focus);
                decimal time = EditDialog.Number(row.Seconds, Metric.BuffSeconds, 0.1m, focus);
                effect = new SampleEffect(stacks, time);
            }
            sample = sample.WithEffect(id, effect);
        }
        return sample;
    }
}
