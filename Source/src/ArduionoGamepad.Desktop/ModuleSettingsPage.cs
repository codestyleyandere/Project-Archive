using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

/// <summary>Управление доступными разделами. Профили не зависят от видимости вкладок.</summary>
internal sealed partial class Dashboard
{
    private readonly LocalCatalog<ModuleOptions> _moduleFile;
    private HashSet<string> _hidden = [];
    private string? _moduleError;

    // Отсутствие ключа в списке скрытых означает включённый пункт.
    private bool Enabled(string key) => !_hidden.Contains(key);
    // Сохраняем порядок карточек из реестра после исключения выключенных профессий.
    private ModuleCatalog.Job[] VisibleJobs => ModuleCatalog.Jobs.Where(job => Enabled(job.Key)).ToArray();
    // Один и тот же ключ должен использоваться в меню и в форме настроек.
    private static string CombatKey(PveMode mode) => ModuleCatalog.ForCombat(mode);

    /// <summary>Дочерние флажки запоминаются, даже если пользователь выключил целый раздел.</summary>
    private bool Available(Section section)
    {
        if (section == Section.Modules) return true;
        if (section is Section.Settings or Section.Journal) section = Section.Overview;
        var entry = ModuleCatalog.Pages.Single(page => page.Section == section);
        if (!Enabled(entry.Key)) return false;
        return section switch
        {
            Section.Overview => VisibleJobs.Length > 0,
            Section.Pve => ModuleCatalog.Combat.Any(item => Enabled(CombatKey(item.Mode))),
            Section.Pvp => ModuleCatalog.Matches.Any(item => Enabled(ModuleCatalog.ForMatch(item.Mode))),
            _ => true
        };
    }

    // Если отключены все разделы, открыть окно всё равно можно и вернуть любой из них.
    private Section StartSection => ModuleCatalog.Pages.FirstOrDefault(page => Available(page.Section))?.Section
        ?? Section.Modules;

    /// <summary>Загрузка безопасна при отсутствии или повреждении файла. Чужие правки не затираются.</summary>
    private void LoadModules()
    {
        try
        {
            _hidden = [.. _moduleFile.Load(ModuleOptions.Defaults).Disabled];
            _moduleError = null;
        }
        catch (Exception error) when (IsUserError(error))
        {
            _hidden = [.. ModuleOptions.Defaults.Disabled];
            _moduleError = error.Message;
        }
        SelectVisibleJob();
    }

    /// <summary>Отдаём приоритет прежней карточке, затем первому оставшемуся занятию.</summary>
    private void SelectVisibleJob()
    {
        var jobs = VisibleJobs;
        if (jobs.Length == 0 || jobs.Any(job => _craft != null ? job.Craft == _craft : job.Basic == _job))
            return;
        SelectJob(jobs[0]);
    }

    // Выбираем одну карточку и закрываем журнал предыдущего занятия.
    private void SelectJob(ModuleCatalog.Job job)
    {
        _craft = job.Craft;
        if (job.Basic.HasValue) _job = job.Basic.Value;
        _craftJournal = false;
    }

    /// <summary>Сеанс и незаконченная форма не должны потерять свою кнопку возврата.</summary>
    private bool IsInUse(string key)
    {
        if (PvpActive && (key == "Pvp" || key == ModuleCatalog.ForMatch(MatchPlan.Mode)))
            return true;
        if (!PveActive && _pveForm == null) return false;
        var mode = Plan.Mode;
        return ModuleCatalog.ForCraft(mode) is { } job
            ? key == "Professions" || key == job.Key
            : key == "Pve" || key == CombatKey(mode);
    }

    /// <summary>Применяем флажки только после записи на диск. Сброс касается только меню.</summary>
    private void SaveModules(HashSet<string> next)
    {
        double offset = _body.VerticalOffset;
        try
        {
            _moduleFile.Save(new(1, [.. next.Order(StringComparer.Ordinal)]));
            _hidden = next;
            _moduleError = null;
            SelectVisibleJob();
            if (!PvpActive && _match != null && !Enabled(ModuleCatalog.ForMatch(_match.Profile.Mode)))
            {
                _match = null;
                _pvpReportPath = null;
            }
        }
        catch (Exception error) when (IsUserError(error))
        {
            _moduleError = error.Message;
        }
        Draw();
        _body.ScrollToVerticalOffset(_moduleError == null ? offset : 0);
    }

    // Проверяем занятость даже при вызове вне обработчика флажка. Сохраняем копию набора.
    private void ToggleModule(string key, bool visible)
    {
        if (!visible && IsInUse(key)) return;
        var next = new HashSet<string>(_hidden);
        if (visible) next.Remove(key);
        else next.Add(key);
        SaveModules(next);
    }

    /// <summary>Показывает пункты в две колонки. Серые флажки относятся к открытой задаче или форме.</summary>
    private Border ModuleGroup(string title, Icon image, IEnumerable<(string Key, string Title)> options)
    {
        var grid = new UniformGrid { Columns = 2 };
        foreach (var (key, caption) in options)
        {
            var box = Check(caption, Enabled(key), value => ToggleModule(key, value))
                .Id("module." + key, caption);
            box.Content = Txt(caption, Ink, 13, wrap: true);
            box.IsEnabled = _moduleError == null && !IsInUse(key);
            if (!box.IsEnabled)
            {
                ToolTipService.SetShowOnDisabled(box, true);
                box.ToolTip = _moduleError ?? "Сначала завершите сеанс или сохраните открытую форму.";
            }
            grid.Children.Add(box.Space(8, 8, 8, 8));
        }
        return PanelBox(image, title, grid.Space(6, 4, 6, 4));
    }

    // Собираем четыре группы и постоянную команду возврата стандартной видимости.
    private FrameworkElement ModuleSettings()
    {
        var reset = Btn("По умолчанию", () => SaveModules([.. ModuleOptions.Defaults.Disabled]), Icon.Reset,
            small: true).Id("modules.reset");
        reset.IsEnabled = _moduleError == null;
        var page = Stack(Row((-1, Txt("Настройки программы", strong: true)), (0, reset)));
        if (_moduleError != null)
        {
            var retry = Btn("Перечитать", () => { LoadModules(); Draw(); }, Icon.Reset, small: true).Id("modules.reload");
            // Файл мог поменяться в другом окне. Не позволяем ему спрятать открытую задачу.
            retry.IsEnabled = !PveActive && !PvpActive && _pveForm == null;
            page.Children.Add(Row((-1, Txt(_moduleError, Red, 13, wrap: true)), (0, retry.Space(left: 8))).Space(top: 8));
        }
        page.Children.Add(Txt("Изменения сохраняются сразу. Можно скрыть весь раздел или отдельные занятия. " +
            "Профили и маршруты остаются на компьютере.", Muted, 13, wrap: true).Space(top: 6));
        if (PveActive || PvpActive || _pveForm != null)
            page.Children.Add(Txt("Прежде чем скрыть занятый раздел, завершите сеанс или сохраните открытую форму.",
                Amber, 13, wrap: true).Space(top: 6));
        page.Children.Add(ModuleGroup("Разделы", Icon.Settings,
            ModuleCatalog.Pages.Select(p => (p.Key, p.Caption))).Space(top: 12));
        page.Children.Add(ModuleGroup("Профессии", Icon.Bag,
            ModuleCatalog.Jobs.Select(job => (job.Key, job.Name))).Space(top: 12));
        page.Children.Add(ModuleGroup("Режимы PvE", Icon.Target,
            ModuleCatalog.Combat.Select(item => (CombatKey(item.Mode), item.Name))).Space(top: 12));
        page.Children.Add(ModuleGroup("Режимы PvP", Icon.Swords,
            ModuleCatalog.Matches.Select(item => (ModuleCatalog.ForMatch(item.Mode), item.Name))).Space(top: 12));
        return page;
    }
}
