using ArduionoGamepad.Core.Host;
using ArduionoGamepad.Core.Logic.Pve;
using ArduionoGamepad.Core.Model.Farming;

namespace ArduionoGamepad.Desktop;

/// <summary>
/// Связывает одну страницу профилей со штатными настройками всех занятий.
/// Здесь выбирается вид записи. Изменение файлов и проверка параметров живут в Core.
/// </summary>
internal sealed partial class Dashboard
{
    private FarmWorkspace? _farm;
    private string? _farmApplied;

    /// <summary>Нельзя подменять параметры и открывать вторую форму посреди сеанса.</summary>
    private bool FarmBusy => PveActive || PvpActive || _pveForm != null;

    // Добавляем одну точку входа у выбора занятия, сохраняя глобальные команды сеанса на других страницах.
    private FrameworkElement WithFarmButton(FrameworkElement selector)
    {
        // Глобальная панель активного сеанса может находиться даже на странице справки.
        if (!InProfession && _section is not (Section.Pve or Section.Pvp)) return selector;
        var profiles = Btn("Профили", OpenFarm, Icon.Group, small: true).Id("farm.open", "Профили фарма");
        profiles.Height = 37;
        profiles.IsEnabled = !FarmBusy;
        profiles.ToolTip = FarmBusy
            ? "Сначала завершите сеанс или сохраните открытую форму."
            : "Записать, загрузить, переименовать или перенести профиль";
        ToolTipService.SetShowOnDisabled(profiles, true);
        return Row((-1, selector), (0, profiles.Space(left: 10)));
    }

    /// <summary>Ключ разделяет даже ручное снятие шкур и его вариант с маршрутом.</summary>
    private (string Key, string Caption) FarmActivity()
    {
        if (_section == Section.Pvp)
            return (ModuleCatalog.ForMatch(MatchPlan.Mode), ModuleCatalog.Matches.Single(m => m.Mode == MatchPlan.Mode).Name);
        if (!OnTrialPage)
            return (ModuleCatalog.Jobs.Single(j => j.Basic == _job).Key, Info.Title);
        var mode = Plan.Mode;
        string caption = mode switch
        {
            PveMode.Skin => "Снятие шкур · ручной бой",
            PveMode.SkinRoute => "Снятие шкур · маршрут",
            _ when IsCraft(mode) => CraftName(mode),
            _ => ModuleCatalog.Combat.Single(m => m.Mode == mode).Name
        };
        return (ModuleCatalog.ForCombat(mode), caption);
    }

    /// <summary>При ошибке исходного файла не выдаём запасной пример за личные настройки.</summary>
    private FarmSetup CaptureFarm()
    {
        if (FarmBusy) throw new InvalidDataException("Завершите сеанс и сохраните открытую форму.");
        if (_section == Section.Pvp)
        {
            if (_pvpLoadError != null) throw new InvalidDataException(_pvpLoadError);
            return PvpSetup.Capture(MatchPlan);
        }
        if (OnTrialPage)
        {
            if (_pveLoadError != null) throw new InvalidDataException(_pveLoadError);
            return PveSetup.Capture(Plan);
        }
        return new ProfessionSetup(_job, Settings);
    }

    // Открываем каталог по выбранной специализации без нового окна и без запуска занятия.
    private void OpenFarm()
    {
        if (FarmBusy) return;
        var (key, caption) = FarmActivity();
        string directory = Path.GetDirectoryName(_pveStore.FilePath)!;
        var owner = Profile;
        _farm = new FarmWorkspace(caption, owner.Character + " · " + owner.Spec,
            () => new FarmPresetStore(directory, owner.Character, owner.Spec, key),
            CaptureFarm, ApplyFarm, () => Navigate(_section));
        Draw();
        _body.ScrollToTop();
    }

    /// <summary>
    /// Все изменения проходят через те же хранилища, что и обычные формы.
    /// В случае ошибки пользователь остаётся в библиотеке с выбранной записью.
    /// </summary>
    private void ApplyFarm(FarmPreset preset)
    {
        if (FarmBusy || preset.Settings.ActivityKey() != FarmActivity().Key)
            throw new InvalidDataException("Вид занятия изменился. Откройте профили заново.");
        switch (preset.Settings)
        {
            case ProfessionSetup job when InProfession && !InCraft && job.Job == _job:
                _character = _profiles.Apply(_character, _job, job.Choice);
                Session.Events.Add((DateTime.Now.ToString("HH:mm:ss"), $"Загружен профиль «{preset.Name}»"));
                break;
            case PveSetup trial when OnTrialPage:
                if (_pveLoadError != null) throw new InvalidDataException(_pveLoadError);
                SetPlan(trial.Apply(Plan));
                _pveError = null;
                _craftJournal = false;
                break;
            case PvpSetup match when _section == Section.Pvp:
                if (_pvpLoadError != null) throw new InvalidDataException(_pvpLoadError);
                SaveMatchSettings(match.Apply(MatchPlan));
                _pvpError = null;
                break;
            default:
                throw new InvalidDataException("Этот профиль относится к другому занятию.");
        }
        _farmApplied = preset.Name;
        Navigate(_section);
    }

    /// <summary>Подтверждение живёт до следующего изменения страницы.</summary>
    private FrameworkElement ShowFarmNotice(FrameworkElement content)
    {
        if (_farmApplied == null) return content;
        var notice = Txt($"Загружен профиль «{_farmApplied}»", Green, 13, true, true).Id("farm.applied");
        _farmApplied = null;
        var close = Tool("Скрыть сообщение", Icon.Close, DrawBody).Id("farm.dismiss");
        return Stack(Row((-1, notice), (0, close)).Space(bottom: 6), content);
    }
}
