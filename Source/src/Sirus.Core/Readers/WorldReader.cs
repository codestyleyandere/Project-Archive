using Sirus.Core.Memory;
using Sirus.Core.Model;

namespace Sirus.Core.Readers;

public interface IWorldReader
{
    bool TryRead(out WorldSnapshot snapshot);
}

/// <summary>Stage A stub. Checks the catalog without interpreting an unknown data layout.</summary>
public sealed class WorldReader(OffsetsResolver resolver, ProcessMemory module) : IWorldReader
{
    public bool TryRead(out WorldSnapshot snapshot)
    {
        snapshot = null!;
        if (!module.IsAlive)
            return false;
        foreach (string name in resolver.Names)
            resolver.Resolve(name, module);

        // A signature match does not establish a complete snapshot.
        return false;
    }
}

/// <summary>Explicit local fixture, independent of the offsets catalog.</summary>
public sealed class SimulatedWorldReader(WorldSnapshot sample, TimeProvider clock) : IWorldReader
{
    public bool TryRead(out WorldSnapshot snapshot)
    {
        snapshot = sample with { TimestampMs = clock.GetUtcNow().ToUnixTimeMilliseconds() };
        return true;
    }
}
