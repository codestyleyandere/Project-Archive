namespace ArduionoGamepad.Desktop;

// Вверху показываем выбранное состояние, затем обе версии и первую причину расхождения.
// Длинные списки эффектов, правил и ударов раскрываются по запросу.
internal sealed partial class ComparisonWorkspace
{
    // Раскрываем параметры шага, чтобы результаты обеих версий можно было воспроизвести вручную.
    private StackPanel StateDetails(CombatSample sample)
    {
        bool hasTarget = sample.Target != TargetKind.None;
        string target = hasTarget ? $"{sample.Target.Label()} · {sample.TargetHealth}%" : "Нет цели";
        var line = Txt($"Персонаж {sample.Health}%    ·    {target}    ·    Ресурсы {sample.Primary}% / {sample.Secondary}" +
            $"    ·    Врагов {sample.Enemies}", Ink, 13, true, true).Id("compare.state");
        var fields = SampleFields.For(new Rotation("Оба варианта", [.. Left.Rules, .. Right.Rules]));
        string[] unavailable = [.. fields.Abilities.Where(ability => !sample.Ready(ability))];
        var ready = Txt(unavailable.Length == 0 ? "Все способности доступны" :
            "Недоступны · " + string.Join(", ", unavailable.Take(3)) +
            (unavailable.Length > 3 ? $" и ещё {unavailable.Length - 3}" : ""), Muted, 13, wrap: true)
            .Id("compare.ready");
        string Status(bool flag) => flag ? "да" : "нет";
        string Additional()
        {
            var info = new List<string>
            {
                $"Союзник {sample.AllyHealth}%   ·   В бою — {Status(sample.InCombat)}   ·   Нападение — {Status(sample.Attacked)}"
            };
            if (hasTarget)
                info.Add($"До цели {sample.Distance:0.#} м   ·   Можно прервать — {Status(sample.Interruptible)}");
            foreach (string ability in fields.Abilities)
                info.Add($"{ability} — {(sample.Ready(ability) ? "доступна" : "недоступна")}");
            foreach (var id in fields.Effects)
            {
                var effect = sample.Effect(id);
                string value = id.Unit == Unit.Target && !hasTarget ? "нет цели" :
                    effect == null ? "нет" : $"{effect.Stacks} шт. · {effect.Seconds:0.#} с";
                info.Add($"{id.Unit.Label()} · {(id.Debuff ? "дебафф" : "бафф")} «{id.Name}» — {value}");
            }
            return string.Join("\n", info);
        }
        return Stack(line, More("Все параметры", "compare.fields", Additional, ready).Space(top: 3));
    }

    // Подробный текст вычисляем при раскрытии, не нагружая обзор всех шагов.
    private static StackPanel More(string label, string id, Func<string> read, TextBlock? summary = null)
    {
        var detail = Txt("", Muted, 13, wrap: true).Id(id + ".text");
        detail.Visibility = Visibility.Collapsed;
        var toggle = Btn(label, () =>
        {
            if (detail.Visibility == Visibility.Visible)
                detail.Visibility = Visibility.Collapsed;
            else
            {
                if (detail.Text.Length == 0)
                    detail.Text = read();
                detail.Visibility = Visibility.Visible;
            }
        }, Icon.Chevron, "Flat", Blue, true).Id(id);
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        return Stack(summary == null ? toggle : Row((-1, summary), (0, toggle.Space(left: 4))),
            detail.Space(top: 4));
    }

    // Два результата одного шага показываем с общей строкой первого различия.
    private static StackPanel Results(StepComparison result)
    {
        string text = result.Difference ?? "Обе версии дают одинаковый результат на этом шаге.";
        var reason = Txt(text, result.Changed ? "#925600" : Green, 13, true, true).Id("compare.reason");
        var explanation = Frame(reason, result.Changed ? "#FFF8EA" : "#EEF8F2",
            result.Changed ? "#E8CF9C" : "#BEDFCE", padding: new Thickness(13, 9, 13, 9));
        var sides = Row((-1, ResultCard("А", "a", result.Left)), (10, new Border()),
            (-1, ResultCard("Б", "b", result.Right)));
        return Stack(explanation, sides.Space(top: 10));
    }

    // Подпись версии и ход учебного поединка относятся только к переданному результату.
    private static Border ResultCard(string letter, string id, ComparisonSide side)
    {
        var duel = side.Duel;
        string prefix = "compare." + id;
        var action = Txt(side.Choice.Next, Blue, 16, true, true).Id(prefix + ".action");
        var selected = Txt(side.Choice.Summary, Muted, 13, wrap: true).Space(top: 3);
        string text = duel.Defeated ? "Учебная победа" : duel.Reason;
        var outcome = Txt(text, duel.Defeated ? Green : Amber, 13, true, true).Id(prefix + ".outcome");
        var time = Txt($"Эффектов {duel.Applied}   ·   {duel.Duration.TotalSeconds:0.#} с", Ink, 13).Id(prefix + ".time");
        string Trace()
        {
            var lines = new List<string>();
            foreach (var decision in side.Choice.Decisions)
            {
                lines.Add($"№{decision.Priority} · {decision.Rule.Ability} · {decision.Reason}");
                if (decision.Rule.When.Children.Length > 0)
                    lines.Add(decision.Detail);
            }
            if (duel.Steps.Length > 0)
                lines.Add("\nУчебный бой");
            foreach (var step in duel.Steps)
                lines.Add($"{step.Ability} · {step.Reason} · {step.PreviousHealth} → {step.Health}%");
            return lines.Count == 0 ? "Нет правил для проверки." : string.Join("\n", lines);
        }
        var body = Stack(action, selected, Divider().Space(top: 9, bottom: 8), outcome, time.Space(top: 3),
            More("Разбор", prefix + ".details", Trace).Space(top: 5));
        string target = duel.Final.Target == TargetKind.None ? "Нет цели" : $"Цель · {duel.Final.TargetHealth}%";
        return PanelBox(Icon.Trial, "Версия " + letter, body.Space(13, 10, 13, 8),
            Txt(target, Muted, 13).Id(prefix + ".health"));
    }

    // Навигация по сохранённым шагам не меняет активную ротацию персонажа.
    private Border Series()
    {
        var list = Stack();
        for (int pos = 0; pos < _rows.Length; pos++)
        {
            int index = pos;
            var row = _rows[index];
            if (index != 0)
                list.Children.Add(Divider());
            var step = Btn($"Шаг {index + 1}", () =>
            {
                _index = index;
                Draw();
                ((FrameworkElement)Children[0]).BringIntoView();
            }, style: "Flat", color: Blue, small: true).Id("compare.go." + index);
            if (_index == index)
                step.Background = Paint(Chosen);
            TextBlock Label(string letter, ComparisonSide side) =>
                Txt($"{letter} · {side.Choice.Next} · {side.Duel.Duration.TotalSeconds:0.#} с", Ink, 13, wrap: true);
            var diff = Txt(row.Changed ? "Различие" : "Совпало", row.Changed ? Amber : Green, 13, true);
            list.Children.Add(Row((74, step.Space(right: 7)), (-1, Label("А", row.Left).Space(right: 9)),
                (-1, Label("Б", row.Right).Space(right: 9)), (72, diff)).Space(top: 4, bottom: 4));
        }
        int different = _rows.Count(row => row.Changed);
        var count = Txt($"Отличий · {different}/{_rows.Length}", different == 0 ? Green : Amber, 13, true)
            .Id("compare.differences");
        return PanelBox(Icon.Journal, "Сохранённые шаги", list.Space(12, 3, 12, 3), count);
    }
}
