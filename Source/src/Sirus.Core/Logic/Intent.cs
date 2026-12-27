using Sirus.Core.Model;

namespace Sirus.Core.Logic;

public interface IIntentPlanner
{
    IReadOnlyList<Intent> Plan(WorldSnapshot snapshot, in GcdBudget budget);
}

public sealed record Intent(HidKey Key, IntentKind Kind, int Priority, string Reason);
public enum IntentKind { KeyDown, KeyUp, MouseMove }

public interface IIntentValidator
{
    bool Validate(Intent intent, WorldSnapshot snapshot, in GcdBudget budget, out string? reason);
}
