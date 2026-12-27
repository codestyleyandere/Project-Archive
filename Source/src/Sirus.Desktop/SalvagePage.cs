using Sirus.Core.Logic.Pve;

namespace Sirus.Desktop;

internal sealed partial class Dashboard
{
    internal static readonly string[] SalvageLabels = ["Выключено", "Разобрать сумки", "Только новая добыча"];

    private void SalvageStats(StackPanel content, PveSession? run)
    {
        if (Plan.Mode == PveMode.Disenchant)
            content.Children.Add(PveValue("Выбрано / всего", $"{Bag.Count} / {Bag.Rows.Length}", "selected"));
        content.Children.Add(PveValue("Распылено вещей", $"{run?.Disenchanted ?? 0}", "salvaged"));
        string mats = run == null || run.Materials.Count == 0 ? "—" :
            string.Join(", ", run.Materials.Select(m => $"{m.Key} ×{m.Value}"));
        content.Children.Add(PveValue("Материалы", mats, "materials"));
        if (run?.NeedsBagCheck == true)
            content.Children.Add(Txt("Очередь отменена. Перед новым примером сверить сумки.", Amber, 13, wrap: true));
    }

    private Border BagPanel()
    {
        var list = Stack().Space(14, 4, 14, 9);
        var review = Bag;
        foreach (var row in review.Rows)
        {
            var item = row.Item;
            if (list.Children.Count > 0) list.Children.Add(Divider());
            string origin = item.ReceivedIn == Guid.Empty ? "до старта" : item.Source == Origin.Reward ? "награда" : "новая добыча";
            var check = Check(item.Name, review.Selected(item.Id), value =>
            {
                review.Select(item.Id, value);
                RefreshPve();
            }).Id("pve.item." + item.Slot);
            check.IsEnabled = row.Exclusion == null && !review.Confirmed;
            string why = row.Exclusion ?? (_trial?.Processed(item.Id) == true ? "Результат подтверждён" :
                _trial?.InProgressItem == item.Id ? "Жду подтверждения" :
                !review.Selected(item.Id) ? "Снята отметка" :
                _trial?.Report != null ? "Не обработано" : "Разрешено фильтром");
            var line = Row((-36, check), (-28, Txt($"{item.Id} · {origin}", Muted, 13, wrap: true)),
                (-36, Txt(why, row.Exclusion == null ? Blue : Muted, 13, wrap: true)));
            line.ToolTip = $"Ячейка {item.Slot} · уровень {item.Level} · экземпляр {item.Id}";
            list.Children.Add(line.Space(top: 7, bottom: 7));
        }
        var reset = Btn(_trial?.NeedsBagCheck == true ? "Сверить сумки" : "Новый пример",
            () => PveAction(() => SetPlan(Plan)), Icon.Reset, small: true).Id("pve.review");
        reset.IsEnabled = !PveActive && _pveLoadError == null;
        return PanelBox(Icon.Group, review.Confirmed ? "Партия · тестовые сумки" : "Предпросмотр · тестовые сумки",
            list, reset);
    }
}

internal sealed partial class PveForm
{
    private void SalvageFields(SalvagePlan plan)
    {
        Card("Обработка вещей",
            Option("salvage", "Режим", (int)plan.Mode, Dashboard.SalvageLabels),
            Option("quality", "Качество", (int)plan.Quality, "Зелёное", "Редкое", "Эпическое"),
            Entry("min", "Уровень от", plan.MinLevel), Entry("max", "Уровень до", plan.MaxLevel),
            Option("type", "Тип экипировки", (int)plan.Gear, "Любой", "Оружие", "Кольцо", "Плащ"),
            Option("source", "Источник", (int)plan.Source, "Любой известный", "Добыча", "Создание", "За задание"));
        Card("Защита · запрет важнее разрешения",
            Entry("allow", "Разрешить, через запятую", plan.Allow, 512),
            Entry("never", "Никогда не распылять", plan.Never, 512),
            Flag("rewards", "Разрешить проверку наград за задания", plan.AllowRewards),
            Txt("Надетые вещи, комплекты, избранное, квестовые и заблокированные предметы всегда исключены. Неизвестные данные запрещают действие.", Muted, 13, wrap: true));
    }

    private SalvagePlan ReadSalvage() => _profile.Salvage with
    {
        Mode = (SalvageMode)Index("salvage"), Quality = (Quality)Index("quality"), Gear = (Gear)Index("type"),
        Source = (Origin)Index("source"), MinLevel = Number("min"), MaxLevel = Number("max"),
        Allow = Value("allow"), Never = Value("never"), AllowRewards = EnabledField("rewards")
    };
}
