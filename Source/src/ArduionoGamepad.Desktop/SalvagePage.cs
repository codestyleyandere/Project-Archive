using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Экран распыления. Перед подтверждением показывает выбранные вещи и причины исключения остальных.

internal sealed partial class Dashboard
{
    internal static readonly string[] SalvageLabels = ["Выключено", "Разобрать сумки", "Только новая добыча"];

    // Выводим подтверждённые результаты распыления и наличие конфликта для сверки.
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

    /// <summary>Списки действуют по названию. Проверка каждого экземпляра ниже всегда обязательна.</summary>
    private Border ItemRulesPanel()
    {
        var plan = Plan.Salvage;
        var edit = Btn("Выбрать вещи", () => EditPve(), Icon.Edit, small: true).Id("salvage.choose");
        edit.IsEnabled = !PveActive && _pveLoadError == null;
        string allowed = string.IsNullOrWhiteSpace(plan.Allow) ? "Ничего" : plan.Allow;
        string denied = string.IsNullOrWhiteSpace(plan.Never) ? "Нет дополнительных запретов" : plan.Never;
        var rules = Stack(PveValue("Распылить по фильтру", allowed, "allowed"),
            PveValue("Никогда не распылять", denied, "denied"),
            Txt("Запрет и защита предмета важнее разрешения.", Muted, 13, wrap: true).Space(top: 4));
        return PanelBox(Icon.Disenchant, "Какие вещи распылять", rules.Space(14, 8, 14, 10), edit);
    }

    // Связываем выбранность строки с экземпляром, сохраняя видимой причину исключения каждого предмета.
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

/// <summary>Часть формы параметров распыления и групповых фильтров.</summary>
internal sealed partial class PveForm
{
    // Подбор по названию и быстрые команды редактируют те же разрешения и запреты, что и текстовые поля.
    private void SalvageFields(SalvagePlan plan)
    {
        Card("Какие вещи распылять",
            Entry("allow", "Разрешить, через запятую", plan.Allow, 512),
            Entry("never", "Никогда не распылять", plan.Never, 512));
        // Тот же список экземпляров, что и в предпросмотре. Ручной ввод позволяет добавить другие названия.
        var items = new BagReview(_profile).Rows.Select(row => row.Item.Name).Distinct(StringComparer.OrdinalIgnoreCase);
        var shortcuts = Stack();
        foreach (string item in items)
            shortcuts.Children.Add(ItemShortcut(item));
        Children.Add(PanelBox(Icon.Disenchant, "Названия из тестовых сумок", shortcuts.Space(14, 5, 14, 8)).Space(top: 10));
        Card("Обработка вещей",
            Option("salvage", "Режим", (int)plan.Mode, Dashboard.SalvageLabels),
            Option("quality", "Качество", (int)plan.Quality, "Зелёное", "Редкое", "Эпическое"),
            Entry("min", "Уровень от", plan.MinLevel), Entry("max", "Уровень до", plan.MaxLevel),
            Option("type", "Тип экипировки", (int)plan.Gear, "Любой", "Оружие", "Кольцо", "Плащ"),
            Option("source", "Источник", (int)plan.Source, "Любой известный", "Добыча", "Создание", "За задание"));
        Card("Защита · запрет важнее разрешения",
            Flag("rewards", "Разрешить проверку наград за задания", plan.AllowRewards),
            Txt("Надетые вещи, комплекты, избранное, квестовые и заблокированные предметы всегда исключены. Неизвестные данные запрещают действие.", Muted, 13, wrap: true));
    }

    /// <summary>
    /// Быстрый выбор заполняет те же поля, что и ручной ввод. Правки пока существуют только в форме.
    /// Защищённое снаряжение, неизвестный статус и фильтр качества проверяются отдельно.
    /// </summary>
    private Grid ItemShortcut(string name)
    {
        var allow = (TextBox)_controls["allow"];
        var never = (TextBox)_controls["never"];
        bool Contains(TextBox field) => HuntPlan.Names(field.Text).Contains(name, StringComparer.OrdinalIgnoreCase);
        int Current() => Contains(never) ? 2 : Contains(allow) ? 1 : 0;
        bool syncing = false;
        string ListWith(TextBox field, bool include)
        {
            var others = HuntPlan.Names(field.Text).Where(value => !value.Equals(name, StringComparison.OrdinalIgnoreCase));
            return string.Join(", ", include ? others.Append(name) : others);
        }
        var choice = Choice(["Без разрешения", "Разрешить по фильтру", "Никогда не распылять"], Current(), i =>
        {
            if (syncing) return;
            syncing = true;
            allow.Text = ListWith(allow, i == 1);
            never.Text = ListWith(never, i == 2);
            syncing = false;
        }).Id("salvage.pick." + name, name);
        void ReflectInput(object sender, TextChangedEventArgs args)
        {
            if (syncing) return;
            syncing = true;
            choice.SelectedIndex = Current();
            syncing = false;
        }
        allow.TextChanged += ReflectInput;
        never.TextChanged += ReflectInput;
        return Row((-1, Txt(name, Ink, 13)), (221, choice)).Space(top: 4, bottom: 4);
    }

    // Собираем фильтр для повторной проверки списка перед подтверждением новой партии.
    private SalvagePlan ReadSalvage() => _profile.Salvage with
    {
        Mode = (SalvageMode)Index("salvage"), Quality = (Quality)Index("quality"), Gear = (Gear)Index("type"),
        Source = (Origin)Index("source"), MinLevel = Number("min"), MaxLevel = Number("max"),
        Allow = Value("allow"), Never = Value("never"), AllowRewards = EnabledField("rewards")
    };
}
