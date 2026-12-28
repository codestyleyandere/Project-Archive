using System.Collections.Immutable;

namespace ArduionoGamepad.Core.Logic.Pvp;

/// <summary>
/// Сколько участников противоположной команды выбрали каждого персонажа в текущем эпизоде.
/// Метка отряда и текст рекомендации сами по себе не считаются выбором игрока.
/// </summary>
public sealed record TeamFocus(ImmutableArray<int> Allies, ImmutableArray<int> Enemies)
{
    // Считаем только известные цели живых участников. Для игрока приоритет имеет выбор в окне.
    internal static TeamFocus Count(MatchFrame frame, string? manual)
    {
        static ImmutableArray<int> CountSide(ImmutableArray<TeamMember> actors,
            ImmutableArray<TeamMember> targets, bool includesPlayer, string? manual)
        {
            var counts = new int[targets.Length];
            for (int slot = 0; slot < actors.Length; slot++)
            {
                if (actors[slot].Health <= 0)
                    continue;
                int? selected = actors[slot].SelectedOpponent;
                if (includesPlayer && slot == 0)
                {
                    // Союзник, выбранный для поддержки, не увеличивает счётчики противников.
                    selected = null;
                    for (int i = 0; i < targets.Length; i++)
                        if (targets[i].Name == manual)
                        {
                            selected = i;
                            break;
                        }
                }
                if (selected is int index && (uint)index < counts.Length && targets[index].Health > 0)
                    counts[index]++;
            }
            return [.. counts];
        }

        return new(CountSide(frame.Enemies, frame.Allies, false, null),
            CountSide(frame.Allies, frame.Enemies, true, manual));
    }
}
