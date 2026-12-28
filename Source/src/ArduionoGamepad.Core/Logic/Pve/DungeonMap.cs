namespace ArduionoGamepad.Core.Logic.Pve;

// Маршрут относится только к вымышленной шахте. Режим «Только очередь»
// не входит в подземелье и не использует боевую ротацию.
/// <summary>Учебный групповой поход после подтверждённого входа на поддерживаемую карту.</summary>
public sealed partial class PveSession
{
    /// <summary>Продолжает после ручного подтверждения механики только при соответствующем вопросе.</summary>
    public void ConfirmMechanic()
    {
        if (!Running || !WaitingForPlayer || Phase != DungeonPhase.Mechanic)
            return;
        WaitingForPlayer = false;
        Phase = DungeonPhase.Regroup;
        Note("Игрок подтвердил механизм · жду группу у ворот");
    }

    // Переходы от сбора группы до босса. Смерть и ручное действие возвращают группу к сбору.
    private void AdvanceMap()
    {
        switch (Phase)
        {
            case DungeonPhase.Regroup:
                Phase = DungeonPhase.Following;
                Note("Группа готова · путь от входа к воротам шахты");
                break;
            case DungeonPhase.Following:
                if (Review(new("Страж у ворот", false, 2)))
                    Phase = DungeonPhase.Fight;
                break;
            case DungeonPhase.Fight:
                if (QueueExample == DungeonExample.Death && First("fallen", _registrations.ToString()))
                {
                    Deaths++;
                    Phase = DungeonPhase.Dead;
                    Note("Гибель · жду подтверждения воскрешения", JournalKind.Error);
                    break;
                }
                if (QueueExample == DungeonExample.Mechanic && First("lever", _registrations.ToString()))
                {
                    Phase = DungeonPhase.Mechanic;
                    WaitingForPlayer = true;
                    Note("Неизвестный механизм у ворот · нужен игрок");
                    break;
                }
                Note("Ворота открыты · общая цель группы в нижнем зале");
                if (Review(new("Хранитель янтаря", false, Boss: true)))
                    Phase = DungeonPhase.Boss;
                break;
            case DungeonPhase.Dead:
                Phase = DungeonPhase.Return;
                Note("Воскрешение подтверждено · возвращение ко входу");
                break;
            case DungeonPhase.Return:
                Phase = DungeonPhase.Regroup;
                Note("Вернулся к группе · проверяю готовность и общую цель");
                break;
        }
    }
}
