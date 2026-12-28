using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>Выбор и наблюдение маршрутов в существующем окне. Отдельных процессов и окон нет.</summary>
internal sealed partial class Dashboard
{
    /// <summary>Переключение сохраняет только текущую подборку. Во время прохода выбор заблокирован.</summary>
    private ComboBox RouteChoice()
    {
        var book = Plan.Routes;
        var box = Choice(book.Items.Select(r => r.Name), book.Selected,
            index => PveAction(() => SetPlan(Plan.WithRoutes(book with { Selected = index }))))
            .Id("route.choice", "Сохранённый маршрут");
        box.IsEnabled = !PveActive && _pveLoadError == null && book.Active != null;
        return box;
    }

    /// <summary>Показываем оба ограничения и явно указываем, откуда взяты координаты.</summary>
    private string RouteDescription()
    {
        if (Plan.Routes.Active is not { } route)
            return "Создайте маршрут и добавьте точки на учебной схеме.";
        string loot = !route.Loot ? "без сбора" : route.Skin ? "добыча и шкуры" : "сбор добычи";
        if (Plan.IsMaterialRoute)
            loot = $"{route.Material} ×{route.Units} с цели";
        if (route.Loot && Plan.Salvage.Mode == SalvageMode.Fresh)
            loot += " · распыление новой добычи";
        return $"{route.Area} · {loot}\nПовторы · {route.Repeats}   До {route.Minutes} мин   Резерв · {Plan.Hunt.Reserve}";
    }

    /// <summary>Отделяем количество пройденных кругов от количества боёв и фактической добычи.</summary>
    private void RouteStats(StackPanel content, PveSession? run)
    {
        var state = run?.RouteStatus;
        int count = Plan.Routes.Active?.Points.Length ?? 0;
        string place = state == null ? $"0/{count}" : $"{state.Position}/{count} · {state.Place}";
        content.Children.Add(PveValue("Точка", place, "waypoint"));
        content.Children.Add(PveValue("Победы / добыча", $"{run?.Kills ?? 0} / {run?.Loot ?? 0}", "routeKills"));
        if (Plan.IsMaterialRoute && Plan.Routes.Active is { } route)
        {
            int collected = Plan.Mode == PveMode.ClothRoute ? run?.Cloth ?? 0 : run?.Leather ?? 0;
            content.Children.Add(PveValue(route.Material, $"{collected} шт.", "material"));
            if (Plan.Mode == PveMode.SkinRoute)
                content.Children.Add(PveValue("Обработано туш", $"{run?.Skinned ?? 0}", "skinned"));
        }
        else if (Plan.Mode == PveMode.DungeonRoute)
            content.Children.Add(PveValue("Побеждено боссов", $"{state?.Bosses ?? 0}", "bosses"));
        else
            content.Children.Add(PveValue("Туши / кожа", $"{run?.Skinned ?? 0} / {run?.Leather ?? 0}", "skins"));
        if (Plan.Salvage.Mode == SalvageMode.Fresh)
            SalvageStats(content, run);
    }

    /// <summary>
    /// Редактирование и подтверждение удаления происходят на месте. Отмена не меняет список.
    /// Во время прохода вместо редактора доступны команды шага и завершения после круга.
    /// </summary>
    private Border RoutePanel()
    {
        var route = Plan.Routes.Active;
        var body = Stack().Space(14, 10, 14, 10);
        var commands = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        commands.Content = PveActive ? RouteRunButtons() : RouteCommands(commands);
        if (route != null)
        {
            var state = _trial?.RouteStatus;
            int selected = (state?.Position ?? 0) - 1;
            var map = new RouteDiagram(152).Id("route.map");
            map.Show(route.Points, selected);
            var lines = Stack();
            for (int i = 0; i < route.Points.Length; i++)
            {
                var row = RouteDiagram.Line(route.Points[i], i);
                row.Height = 30;
                var frame = Frame(row, i == selected ? Chosen : "White", padding: new Thickness(8, 0, 8, 0));
                if (i == selected)
                    AutomationProperties.SetItemStatus(frame.Id("route.current"), "Текущая точка");
                lines.Children.Add(frame);
            }
            var list = Scroll(lines);
            list.MaxHeight = 152;
            list.ScrollToVerticalOffset(Math.Max(0, (selected - 2) * 30));
            body.Children.Add(Row((-48, map), (12, new Border()), (-52, list)));
        }
        body.Children.Add(Txt("Демо · положение задаётся на схеме. Движение в игре не записывается.",
            Muted, 13, wrap: true).Space(top: route == null ? 0 : 7));
        return PanelBox(Icon.Route, "Схема маршрута", body, commands);
    }

    // Создание, копирование и удаление действуют только в списке этого вида фарма.
    private StackPanel RouteCommands(ContentControl owner)
    {
        var book = Plan.Routes;
        var create = Btn("Новый", () => EditPve(routeEdit: RouteEdit.Create), Icon.Add, small: true).Id("route.new");
        create.IsEnabled = _pveLoadError == null && book.Items.Length < RouteBook.MaxRoutes;
        if (book.Active == null)
        {
            var example = Btn("Добавить пример", () => PveAction(() =>
            {
                var sample = Plan.Mode switch
                {
                    PveMode.DungeonRoute => RouteBook.DungeonExample(),
                    PveMode.SkinRoute => RouteBook.MaterialExample(skin: true),
                    PveMode.ClothRoute => RouteBook.MaterialExample(skin: false),
                    _ => RouteBook.FromHunt(Plan.Hunt)
                };
                SetPlan(Plan.WithRoutes(sample));
            }), Icon.Reset, small: true).Id("route.example");
            return Inline(create, example.Space(left: 7));
        }
        var copy = Btn("Копия", () => EditPve(routeEdit: RouteEdit.Copy), Icon.Copy, small: true).Id("route.copy");
        copy.IsEnabled = create.IsEnabled;
        var delete = Tool("Удалить маршрут", Icon.Delete, () =>
        {
            var confirm = Btn("Удалить", () => PveAction(() => SetPlan(Plan.WithRoutes(book.RemoveSelected()))),
                Icon.Delete, color: Red, small: true).Id("route.confirm");
            var cancel = Btn("Отмена", () => owner.Content = RouteCommands(owner), small: true).Id("route.keep");
            owner.Content = Inline(Txt("Удалить путь?", Red, 13), confirm.Space(left: 8), cancel.Space(left: 6));
        }, Red).Id("route.delete");
        delete.IsEnabled = _pveLoadError == null;
        return Inline(create, copy.Space(left: 7), delete.Space(left: 7));
    }

    // Команды воспроизведения и остановки повторов зависят от состояния текущего прохода.
    private StackPanel RouteRunButtons()
    {
        var run = _trial!;
        bool requested = run.RouteStatus!.FinishRequested;
        string end = Plan.Mode == PveMode.DungeonRoute ? "После похода" : "После круга";
        var finish = Btn(requested ? "Без повтора" : end, () => PveAction(run.FinishRouteAfterLap),
            Icon.Stop, small: true).Id("route.finish");
        finish.ToolTip = "Завершить после текущего прохода";
        finish.IsEnabled = run.Running && !requested;
        return _narrow ? Inline(finish) : Inline(finish.Space(right: 9), StepButtons());
    }
}
