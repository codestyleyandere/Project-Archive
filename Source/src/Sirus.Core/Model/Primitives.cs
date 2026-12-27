using System.Runtime.InteropServices;

namespace Sirus.Core.Model;

public readonly record struct HidKey(ushort Id);

[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 8)]
public readonly record struct WoWGuid(ulong Raw)
{
    public bool IsEmpty => Raw == 0;
}

[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
public readonly record struct Vec3
{
    public readonly float X, Y, Z;

    public Vec3(float x, float y, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
            throw new ArgumentException("Координаты должны быть конечными числами.");
        (X, Y, Z) = (x, y, z);
    }
}

public static class Heading
{
    public static float Normalize(float radians)
    {
        if (!float.IsFinite(radians))
            throw new ArgumentOutOfRangeException(nameof(radians));
        return MathF.IEEERemainder(radians, MathF.Tau);
    }
}
