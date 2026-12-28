using ArduionoGamepad.Core.Logic;
using ArduionoGamepad.Core.Logic.Pvp;

namespace ArduionoGamepad.Desktop;

// Экран матча. Показывает состав, состояние цели, тактическую подсказку и подтверждённую статистику.

internal sealed partial class Dashboard
{
    // Собираем текущую фазу, ручной выбор и рекомендации по последнему доступному кадру.
    private Border MatchCard(PvpSession run, TeamFocus? selections)
    {
        var plan = run.Profile;
        var title = Txt(run.Current, run.NeedsRefresh ? Amber : Blue, 15, true, true).Id("pvp.task");
        var metadata = Txt($"{run.Field} · {plan.RoleName} · {plan.Character} / {plan.Spec}",
            Muted, 13, wrap: true).Id("pvp.field");
        var body = Stack(metadata, title.Space(top: 7));
        if (plan.DualQueue && !run.Pending.IsEmpty)
        {
            var tickets = Stack().Id("pvp.tickets");
            foreach (var ticket in run.Pending)
            {
                var time = ticket.RemainingSeconds == 0 ? "Приглашение готово" : $"Через {ticket.RemainingSeconds} с";
                var line = Row((-1, Txt(ticket.Name, Muted, 13)), (0, Txt(time, Ink, 13, true)));
                tickets.Children.Add(line.Space(top: 4));
            }
            body.Children.Add(tickets.Space(top: 5));
        }
        if (run.NeedsRefresh)
        {
            body.Children.Add(Btn("Проверить новый пример", () => PvpAction(run.RefreshExample),
                Icon.Reset, small: true).Id("pvp.refresh").Space(top: 9));
        }
        else if (run.State == SessionState.Paused)
            body.Children.Add(Txt("Время остановлено. Для следующего шага нажмите «Продолжить».",
                Amber, 13, wrap: true).Space(top: 6));
        else if (run.Phase == PvpPhase.Invitation)
        {
            var accept = Btn("Принять", () => PvpAction(() => run.Answer(true)), Icon.Check, "Primary")
                .Id("pvp.accept");
            var decline = Btn("Отклонить", () => PvpAction(() => run.Answer(false)), Icon.Close)
                .Id("pvp.decline");
            body.Children.Add(Inline(accept, decline.Space(left: 9)).Space(top: 10));
        }
        else if (run.Frame is { } frame)
        {
            body.Children.Add(Txt(frame.Why, Ink, 13, wrap: true).Id("pvp.reason").Space(top: 3));
            if (run.CanChoose)
            {
                var targets = frame.Enemies.Concat(frame.Allies.Skip(1)).ToArray();
                var choices = targets.Select(member =>
                    $"{member.Name} · {(frame.Enemies.Contains(member) ? "враг" : "союзник")}").Prepend("По роли");
                var focus = Choice(choices, Array.FindIndex(targets, t => t.Name == run.Focus) + 1,
                    i => PvpAction(() => run.ChooseFocus(i == 0 ? null : targets[i - 1].Name)))
                    .Id("pvp.focus", "Ваша цель");
                var field = Row((0, Txt("Цель", Muted).Space(right: 9)), (-1, focus));
                if (plan.Mode == PvpMode.Coach)
                {
                    var route = Choice(["По задаче", "С группой", "Оборона"], (int)run.Route,
                        i => PvpAction(() => run.ChooseRoute((Approach)i))).Id("pvp.route", "Тактика");
                    body.Children.Add(Row((-1, field), (0, Txt("Тактика", Muted).Space(14, right: 9)),
                        (-1, route)).Space(top: 9));
                }
                else body.Children.Add(field.Space(top: 9));
                body.Children.Add(Txt(run.Detail, run.Suggestion == null ? Amber : Ink, 13, true, true)
                    .Id("pvp.suggestion").Space(top: 8));
            }
        }
        if (run.NeedsRefresh || run.Phase == PvpPhase.Round && selections == null)
            body.Children.Add(Txt("Цели команд · Нет данных", Muted, 13, true).Id("pvp.noTargets").Space(top: 7));
        else if (run.Frame is { } current && selections != null)
        {
            var alerts = current.Allies.Select((person, i) => (person, count: selections.Allies[i]))
                .Where(item => item.count >= 2)
                .Select(item => $"{item.person.Name} · {item.person.Role.ToLowerInvariant()} · выбрали {item.count}");
            string text = string.Join("   /   ", alerts);
            if (text.Length > 0)
                body.Children.Add(Row((0, Glyph(Icon.Warning, Amber, 16).Space(right: 7)),
                    (-1, Txt(text, Amber, 13, true, true).Id("pvp.focusAlert"))).Space(top: 7));
        }
        if (run is { Running: true, InMatch: true } && plan.Mode != PvpMode.Coach)
        {
            var last = Btn(run.AfterMatch ? "Последний матч" : "Остановиться после матча",
                () => PvpAction(run.FinishCurrent), Icon.Stop, small: true).Id("pvp.after");
            last.IsEnabled = !run.AfterMatch;
            string label = plan.Mode == PvpMode.Arena && run.Frame != null ? "Состав · " : "Счёт · ";
            body.Children.Add(Row((-1, Txt(label + run.Score, Muted, 13, true).Id("pvp.score")),
                (0, last)).Space(top: 9));
        }
        string caption = run.Report != null ? "Итог сеанса" : plan.Mode == PvpMode.Coach
            ? $"Учебный матч  ·  {run.Score}" : "Ход серии";
        return PanelBox(Icon.Target, caption, body.Space(14, 10, 14, 11),
            !_narrow && PvpActive ? PvpSteps() : Txt("Демо", Muted, 13));
    }

    // Раздельно показываем состояние каждого участника, выбор цели соперниками и подтверждённый урон.
    private static Border TeamCard(MatchFrame frame, TeamFocus selections, bool allies)
    {
        var list = Stack().Space(14, 0, 14);
        var rows = allies ? frame.Allies : frame.Enemies;
        var counts = allies ? selections.Allies : selections.Enemies;
        string side = allies ? "ally" : "enemy";
        for (int index = 0; index < rows.Length; index++)
        {
            var member = rows[index];
            if (list.Children.Count > 0) list.Children.Add(Divider());
            bool marked = !allies && frame.Mark == member.Name;
            var name = Txt(member.Name, marked ? Blue : Ink, 13, true);
            name.ToolTip = $"{member.Name} · {member.Role}";
            string detail = member.State != "" ? member.State : member.Role;
            var label = Txt(detail, member.Controlled || member.Casting ? Amber : Muted, 13);
            label.ToolTip = $"{member.Role} · {detail}";
            var bar = Frame(new Border(), "#E5EBF2", radius: 4);
            if (member.Health > 0)
            {
                var fill = Frame(new Border(), member.Health <= 30 ? Amber : Green, radius: 4);
                bar.Child = member.Health == 100 ? fill :
                    Row((-member.Health, fill), (member.Health - 100, new Border()));
            }
            bar.Height = 6;
            var value = Txt(member.Health + "%", Ink, 13, true);
            value.TextAlignment = TextAlignment.Right;
            var range = Txt(member.Distance == 0 ? "Вы" : member.Distance + " м", Muted, 13);
            range.TextAlignment = TextAlignment.Right;
            var line = Row((-7, name.Space(right: 5)), (100, label), (-6, bar.Space(5, right: 6)),
                (39, value), (48, range));
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 26 });
            line.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string id = $"pvp.{side}.{index}";
            int count = counts[index];
            var chosen = Txt($"Выбрали · {count}", count >= 2 ? allies ? Amber : Blue : Muted, 13, count >= 2)
                .Id(id + ".selected", $"Выбрали {member.Name} · {count}");
            chosen.ToolTip = allies ? "Число соперников, выбравших союзника" :
                "Число союзников, выбравших соперника. Ваша цель учитывается при ручном выборе.";
            var damage = Txt(member.TookDamage ? "Урон · есть" : "Урон · нет",
                member.TookDamage ? Red : Muted, 13, member.TookDamage).Id(id + ".damage");
            damage.ToolTip = "Событие урона на этом шаге примера. Выбор цели сам по себе урона не наносит.";
            var status = Row((-1, chosen), (0, damage));
            Grid.SetRow(status, 1);
            Grid.SetColumnSpan(status, line.ColumnDefinitions.Count);
            line.Children.Add(status);
            list.Children.Add(line.Space(top: 3, bottom: 6));
        }
        string tag = allies ? "Здоровье · м" : "Метка · " + frame.Mark;
        return PanelBox(allies ? Icon.Group : Icon.Target, allies ? "Союзники" : "Противники",
            list.Id(allies ? "pvp.allies" : "pvp.enemies"), Txt(tag, Muted, 13));
    }

    // Счётчики относятся ко всей серии. Длительность ожидания и матча выводим раздельно.
    private static Border MatchTotals(PvpSession run)
    {
        static StackPanel Cell(string label, string value, string id)
        {
            var header = Txt(label, Muted, 13);
            var number = Txt(value, Ink, 14, true).Id("pvp." + id);
            return Stack(header, number.Space(top: 3));
        }
        var outcomes = Cell("Победы", $"{run.Wins} / {run.Completed}", "wins");
        var honors = Cell("Честь", run.Profile.Mode == PvpMode.Arena ? "—" : run.Honor.ToString(), "honor");
        var deaths = Cell("Смерти", run.Deaths.ToString(), "deaths");
        var done = Cell("Матчи", $"{run.Completed} / {run.Profile.Matches}", "progress");
        var queue = Cell("Очередь", run.QueueTime.ToString(@"mm\:ss"), "queueTime");
        var battle = Cell("В матче", run.BattleTime.ToString(@"mm\:ss"), "battleTime");
        var stats = Row((-1, done), (-1, outcomes), (-1, honors), (-1, deaths), (-1, queue), (-1, battle));
        string detail = $"Регистрации · {run.Registrations}     Просрочено · {run.ExpiredInvites}     Прервано · {run.Interrupted}";
        if (run.Profile.DualQueue) detail += $"     Снято заявок · {run.Withdrawn}";
        var body = Stack(stats);
        if (run.Profile.Mode != PvpMode.Coach)
            body.Children.Add(Txt(detail, Muted, 13, wrap: true).Id("pvp.totals").Space(top: 8));
        return PanelBox(Icon.Trial, "Статистика", body.Space(14, 9, 14, 10),
            Txt("Время · " + run.Active.ToString(@"hh\:mm\:ss"), Muted, 13, true).Id("pvp.time"));
    }

    // По одной строке на подтверждённый результат с указанием доступности данных о награде.
    private static Border ScoreTable(PvpSession run)
    {
        var rows = Stack().Id("pvp.results").Space(14, 3, 14, 3);
        foreach (var item in run.Results)
        {
            if (rows.Children.Count > 0) rows.Children.Add(Divider());
            var outcome = Txt(item.Won ? "Победа" : "Поражение", item.Won ? Green : Amber, 13, true);
            var reward = Txt(run.Profile.Mode == PvpMode.Arena ? "—" :
                item.Honor.HasValue ? $"+{item.Honor} чести" : "Честь неизвестна", Muted, 13);
            reward.TextAlignment = TextAlignment.Right;
            var row = Row((-1, Txt(item.Map, Ink, 13, wrap: true)), (94, outcome), (84, Txt(item.Score, Ink, 13)),
                (63, Txt(item.Duration.ToString(@"mm\:ss"), Muted, 13)), (115, reward));
            row.MinHeight = 32;
            rows.Children.Add(row);
        }
        return PanelBox(Icon.Check, "Завершённые матчи", rows);
    }

    // Показываем события активной тренировки и ссылку на итоговый файл после завершения.
    private Border MatchLog()
    {
        var list = Stack().Id("pvp.log").Space(14, 9, 14, 9);
        if (_match == null)
        {
            list.Children.Add(Txt("Нажмите «Запуск». «Шаг» показывает следующее событие. «До решения» ускоряет " +
                "пример до вашего выбора или итога. Все участники и награды вымышлены.", Muted, 13, wrap: true));
        }
        else
        {
            foreach (var item in _match.Log.TakeLast(80))
            {
                bool last = item == _match.Log[^1];
                var text = Txt(item.Text, last ? Blue : item.Kind == JournalKind.Skip ? Amber : Ink,
                    13, last, true);
                var line = Row((76, Txt(item.Active.ToString(@"hh\:mm\:ss"), Muted, 13)), (-1, text));
                line.MinHeight = 23;
                TextBlock.SetFontFamily(line, new FontFamily("Consolas"));
                list.Children.Add(line);
            }
        }
        var log = Scroll(list);
        log.MaxHeight = 155;
        log.ScrollChanged += (_, e) => { if (e.ExtentHeightChange > 0) log.ScrollToEnd(); };
        var contents = Stack(log);
        if (_pvpReportPath != null)
        {
            var label = Txt("Отчёт · Data / Reports / " + Path.GetFileName(_pvpReportPath), Muted, 13, wrap: true);
            label.ToolTip = _pvpReportPath;
            contents.Children.Add(label.Id("pvp.report").Space(14, 0, 14, 9));
        }
        return PanelBox(Icon.Journal, "Журнал · тестовые события", contents);
    }
}
