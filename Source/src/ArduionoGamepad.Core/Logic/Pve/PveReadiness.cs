using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pve;

/// <summary>Сведения о выбранной ротации без зависимости ядра от редактора.</summary>
public enum RuleAvailability { Missing, Empty, Disabled, Ready, NoDamage }
/// <summary>Возможные состояния карточки перед запуском.</summary>
public enum ReadinessState { Ready, Missing, Conflict }
/// <summary>Идентификатор места, куда открывается переход для исправления параметра.</summary>
public enum PveCorrection
{
    Rotation, Exclusions, HuntProfile, Loot, Skin, Reserve, Queue, Maps, Level, Fresh, Salvage, Bag, Route
}

/// <summary>Пояснение, ссылка на форму и признак блокировки запуска.</summary>
public sealed record ProfileNotice(PveCorrection Correction, string Message, ReadinessState State, bool Blocks = true);

/// <summary>
/// Предварительная проверка уже загруженного профиля. Не создаёт сеанс, не подтверждает
/// предметы и не меняет сохранённые настройки. Короткую цепочку разрешено испытать до её конца.
/// </summary>
public sealed record PveReadiness(string Scope, ImmutableArray<ProfileNotice> Notices)
{
    /// <summary>Разрешает запуск при отсутствии блокирующих замечаний. Предупреждения остаются видны.</summary>
    public bool CanStart => !Notices.Any(n => n.Blocks);
    /// <summary>Выбирает общее состояние с приоритетом конфликтов.</summary>
    public ReadinessState State => Notices.Any(n => n.State == ReadinessState.Conflict)
        ? ReadinessState.Conflict : Notices.IsEmpty ? ReadinessState.Ready : ReadinessState.Missing;

    /// <summary>Сопоставляет настройки, правила, партию и прогресс. Не изменяет профиль и не начинает тренировку.</summary>
    public static PveReadiness Inspect(PveProfile profile, RuleAvailability rules,
        QuestProgress? progress = null, BagReview? bag = null)
    {
        var notes = ImmutableArray.CreateBuilder<ProfileNotice>();
        var hunt = profile.Hunt;
        var dungeon = profile.Dungeon;
        void Conflict(PveCorrection correction, string text) =>
            notes.Add(new(correction, text, ReadinessState.Conflict));
        void Missing(PveCorrection correction, string text, bool blocks = true) =>
            notes.Add(new(correction, text, ReadinessState.Missing, blocks));

        if (profile.NeedsRotation && rules == RuleAvailability.NoDamage && profile.Rotation != null)
            Missing(PveCorrection.Rotation, "Нет включённых правил с уроном в демо. Можно проверить рекомендации, " +
                "но победа и добыча за бой не засчитаются.", false);
        else if (profile.NeedsRotation && (profile.Rotation == null || rules != RuleAvailability.Ready))
            Missing(PveCorrection.Rotation, rules switch
            {
                RuleAvailability.Empty => "Добавьте хотя бы одно правило в выбранную ротацию.",
                RuleAvailability.Disabled => "В ротации выключены все правила. Включите хотя бы одно.",
                _ => "Сохранённая ротация не найдена. Выберите другую или создайте новую."
            });

        if (profile.Mode is PveMode.Hunt or PveMode.Skin || profile.Combined && !profile.UsesQuests)
        {
            var excluded = HuntPlan.Names(hunt.Exclude).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (HuntPlan.Names(hunt.Species).All(excluded.Contains))
                Conflict(profile.Combined ? PveCorrection.HuntProfile : PveCorrection.Exclusions,
                    "Все выбранные виды попали в исключения. Уберите хотя бы один вид из списка исключений.");
        }

        if (profile.Mode == PveMode.Hunt)
        {
            if (!hunt.Loot && hunt.Goal is HuntGoal.Leather or HuntGoal.Loot)
                Conflict(PveCorrection.Loot, "Цель требует добычи. Включите сбор обычной добычи.");
            if (!hunt.Skin && hunt.Goal == HuntGoal.Leather)
                Conflict(PveCorrection.Skin, "Для цели по коже включите снятие шкур после боя.");
        }
        if ((profile.Mode is PveMode.Hunt or PveMode.Skin or PveMode.Leveling) &&
            hunt.FreeSlots <= hunt.Reserve)
            Conflict(profile.Combined ? PveCorrection.HuntProfile : PveCorrection.Reserve,
                $"Свободно мест · {hunt.FreeSlots}. Для старта нужно больше, чем резерв {hunt.Reserve}.");

        if (profile.IsRoute)
        {
            if (profile.Routes.Active == null)
                Missing(PveCorrection.Route, "Запишите маршрут или создайте копию примера.");
            else if (profile.Mode is PveMode.MobRoute or PveMode.SkinRoute)
            {
                var excluded = HuntPlan.Names(hunt.Exclude).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (profile.Routes.Active.Points.Where(p => p.Action == WaypointAction.Fight).All(p => excluded.Contains(p.Enemy)))
                    Conflict(PveCorrection.HuntProfile, "Все противники маршрута исключены в параметрах фарма.");
            }
            if (hunt.FreeSlots <= hunt.Reserve)
                Conflict(PveCorrection.HuntProfile, "Для маршрута нужно больше свободных мест. Проверьте резерв в параметрах фарма.");
        }

        if (profile.Mode == PveMode.Dungeon)
        {
            if (dungeon.Role != DungeonRole.Fighter)
                Conflict(PveCorrection.Queue, $"Роль «{dungeon.RoleName}» доступна только в очереди. Для похода нужен боец.");
            if (!dungeon.Maps.Contains(DungeonPlan.Mine))
                Conflict(PveCorrection.Maps, $"У группы есть маршрут только для «{DungeonPlan.Mine}». Добавьте эту карту.");
            else if (dungeon.Maps.Length > 1)
                Missing(PveCorrection.Maps, "Если выпадет другая карта, потребуется решение игрока.", false);
        }

        if (profile.Combined && profile.Leveling.BagExample && !profile.Leveling.Fresh)
            Conflict(PveCorrection.Fresh, "Этот пример проверяет распыление. Включите «Только новая добыча» или смените пример.");
        if (profile.Mode == PveMode.Disenchant)
        {
            if (profile.Salvage.Mode == SalvageMode.Off)
                Missing(PveCorrection.Salvage, "Выберите разбор сумок или обработку новой добычи.");
            else if (bag == null || bag.Confirmed || bag.Count == 0)
                Missing(PveCorrection.Bag, bag?.Confirmed == true ? "Партия уже подтверждена. Откройте новый пример." :
                    "Нет выбранных вещей. Проверьте фильтр и отметки в списке.");
        }

        string scope = profile.Mode switch
        {
            _ when profile.IsRoute => profile.Routes.Active is { } route ?
                $"{PveSession.DescribeGoal(profile)} · точек {route.Points.Length} · до {route.Minutes} мин" : "Нет маршрута",
            PveMode.Queue => $"Только очередь · {dungeon.RoleName} · карт в списке {dungeon.Maps.Length}",
            PveMode.Dungeon => $"Боец · «{DungeonPlan.Mine}»",
            PveMode.Leveling => $"До уровня 40 · один поход · боец · «{DungeonPlan.Mine}»",
            PveMode.Disenchant => $"Отмечено предметов · {bag?.Count ?? 0}",
            PveMode.Quest => profile.Quest.Story.Name,
            _ => PveSession.DescribeGoal(profile)
        };

        if (profile.Mode == PveMode.Quest)
        {
            var quest = profile.Quest;
            var book = progress ?? QuestProgress.Initial(quest.Example);
            // В примере ручной сдачи первое задание уже зачтено вне текущей тренировки.
            bool first = !book.FirstDone && quest.Example != QuestExample.HandedIn;
            int pending = (first ? QuestPlan.FirstXp : 0) + (book.SecondDone ? 0 : QuestPlan.SecondXp);
            int limit = book.Level + (book.Xp + pending) / QuestPlan.PerLevel;
            scope = book.Level >= quest.Target ? $"Цель уже достигнута · уровень {book.Level}" :
                $"{quest.Story.Name} · до конца цепочки не более {pending} опыта";
            if (quest.Target > limit)
                Missing(PveCorrection.Level, $"Цель · уровень {quest.Target}. После «{quest.Story.Second}» максимум " +
                    $"{limit}. Можно пройти доступную часть. Следующую цепочку выбирают вручную.", false);
        }
        return new(scope, notes.ToImmutable());
    }
}
