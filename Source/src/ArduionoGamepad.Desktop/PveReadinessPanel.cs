using ArduionoGamepad.Core.Logic.Pve;

namespace ArduionoGamepad.Desktop;

// Объяснение доступности запуска и переходы к исправлениям живут рядом со страницей PvE.
// Саму проверку можно тестировать без окна в Core/Logic/Pve/PveReadiness.cs.
internal sealed partial class Dashboard
{
    // Сопоставляем профиль, ротацию, прогресс и партию до создания сеанса.
    private PveReadiness CheckPve()
    {
        var plan = Plan;
        var rules = PveRotation switch
        {
            null => RuleAvailability.Missing,
            { Rules.IsEmpty: true } => RuleAvailability.Empty,
            var rotation when !rotation.Rules.Any(rule => rule.Enabled) => RuleAvailability.Disabled,
            var rotation when !rotation.Rules.Any(rule => rule.Enabled && rule.Training?.Kind == TrainingKind.Damage)
                => RuleAvailability.NoDamage,
            _ => RuleAvailability.Ready
        };
        return PveReadiness.Inspect(plan, rules, plan.Mode == PveMode.Quest ? Checkpoint : null,
            plan.Mode == PveMode.Disenchant ? Bag : null);
    }

    // Выводим общий статус, замечания и переходы к соответствующим параметрам.
    private Border ReadinessPanel(Border? bags)
    {
        var check = CheckPve();
        var (caption, color) = check.State switch
        {
            ReadinessState.Conflict => ("Конфликт настроек", Red),
            ReadinessState.Missing => ("Не хватает данных", Amber),
            _ => ("Готово к демонстрации", Green)
        };
        var title = Row((0, Glyph(check.State == ReadinessState.Ready ? Icon.Check : Icon.Warning, color, 18)
                .Space(right: 8)),
            (0, Txt(caption, color, 14, true).Id("pve.check.status")),
            (-1, Txt(check.Scope, Ink, 13, wrap: true).Id("pve.check.scope").Space(left: 16)));
        var profile = Txt($"{Plan.Character}  ·  {Plan.Spec}  ·  Локальные тестовые события", Muted, 13, wrap: true)
            .Id("pve.check.profile");
        var body = Stack(title, profile.Space(26, 4));
        foreach (var notice in check.Notices)
        {
            var fix = Correction(notice.Correction, bags);
            var id = notice.Correction == PveCorrection.Rotation ? "pve.missing" : "pve.check." + notice.Correction;
            body.Children.Add(Divider().Space(top: 9));
            body.Children.Add(Row((-1, Txt(notice.Message, Ink, 13, wrap: true).Id(id)),
                (0, fix.Space(left: 10))).Space(top: 7));
        }
        return Frame(body, "White", LineColor, padding: new Thickness(14, 10, 14, 10));
    }

    // Связываем вид замечания с доступной страницей или полем. Отключённые модули учитываем отдельно.
    private Button Correction(PveCorrection target, Border? bags)
    {
        Button ActionButton(string label, Action action) =>
            Btn(label, action, Icon.Arrow, "Flat", Blue, true).Id("pve.fix." + target);
        Button FieldButton(string label, string field) => ActionButton(label, () => EditPve(field));
        Button Switch(string label, PveMode mode) => ActionButton(label, () => PveAction(() =>
        {
            if (!Available(Section.Pve) || !Enabled(CombatKey(mode)))
            {
                Navigate(Section.Modules);
                return;
            }
            SetPlan(Plan with { Mode = mode });
            if (InCraft) Navigate(Section.Pve);
            _body.ScrollToTop();
        }));

        return target switch
        {
            PveCorrection.Route => ActionButton("Создать", () => EditPve(routeEdit: RouteEdit.Create)),
            PveCorrection.Rotation => Available(Section.Rotations)
                ? ActionButton("К ротациям", () => Navigate(Section.Rotations))
                : ActionButton("Включить раздел", () => Navigate(Section.Modules)),
            PveCorrection.Queue => Switch("Только очередь", PveMode.Queue),
            PveCorrection.HuntProfile => Switch("Перейти к фарму", PveMode.Hunt),
            PveCorrection.Exclusions => FieldButton("Исключения", "exclude"),
            PveCorrection.Loot => FieldButton("Сбор добычи", "loot"),
            PveCorrection.Skin => FieldButton("Снятие шкур", "skin"),
            PveCorrection.Reserve => FieldButton("Резерв", "reserve"),
            PveCorrection.Maps => FieldButton("Карты", "mine"),
            PveCorrection.Level => FieldButton("Целевой уровень", "level"),
            PveCorrection.Fresh => FieldButton("Новая добыча", "levelFresh"),
            PveCorrection.Salvage => FieldButton("Режим", "salvage"),
            PveCorrection.Bag when bags != null => ActionButton("К предметам", () => ScrollToPanel(bags)),
            _ => throw new InvalidOperationException("Неизвестный раздел параметров.")
        };
    }

    // Открываем черновик и при необходимости подсвечиваем конкретное поле из проверки.
    private void EditPve(string? field = null, RouteEdit routeEdit = RouteEdit.Modify)
    {
        if (PveActive || _pveLoadError != null) return;
        PveAction(() =>
        {
            _pveForm = new PveForm(Plan, save => PveAction(() =>
            {
                if (save) SetPlan(_pveForm!.Read());
                else _pveForm = null;
                _body.ScrollToTop();
            }), routeEdit);
            _body.ScrollToTop();
        });
        if (field != null && _pveForm != null)
        {
            var control = _pveForm.MarkField(field);
            ScrollToPanel(control);
        }
    }
}

/// <summary>Поддержка перехода от замечания на обзоре к нужному элементу открытой формы.</summary>
internal sealed partial class PveForm
{
    // Открывается черновик с подсветкой нужного поля. До «Сохранить» профиль не меняется.
    /// <summary>Возвращает контрол для прокрутки и откладывает установку фокуса до отображения.</summary>
    public Control MarkField(string key)
    {
        var control = _controls[key];
        control.Background = Paint(Chosen);
        control.Dispatcher.BeginInvoke(() =>
        {
            if (control.IsVisible) control.Focus();
        }, System.Windows.Threading.DispatcherPriority.Input);
        return control;
    }
}
