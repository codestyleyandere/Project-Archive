using System.Runtime.InteropServices;

namespace ArduionoGamepad.Core.Model;

// Базовые типы приложения. Идентификаторы не заменяют сведения о состоянии персонажа.

/// <summary>Условный маркер клавиши в тестах протокола.</summary>
public readonly record struct HidKey(ushort Id);

/// <summary>Идентификатор объекта в переданных данных. Формат поля закреплён контрактом.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 8)]
public readonly record struct WoWGuid(ulong Raw)
{
    /// <summary>Признак отсутствующего идентификатора.</summary>
    public bool IsEmpty => Raw == 0;
}

/// <summary>Три пространственные координаты локальной модели. Не путать с точками схемы маршрута.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12)]
public readonly record struct Vec3
{
    /// <summary>Компоненты X, Y и Z в порядке, который ожидают проверки структуры.</summary>
    public readonly float X, Y, Z;

    /// <summary>Создаёт точку и отклоняет бесконечность и неопределённые значения по каждой оси.</summary>
    public Vec3(float x, float y, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
            throw new ArgumentException("Координаты должны быть конечными числами.");
        (X, Y, Z) = (x, y, z);
    }
}

/// <summary>Общая обработка углов для всех снимков.</summary>
public static class Heading
{
    /// <summary>Приводит конечный угол в радианах к отрезку от минус π до π включительно.</summary>
    public static float Normalize(float radians)
    {
        if (!float.IsFinite(radians))
            throw new ArgumentOutOfRangeException(nameof(radians));
        return MathF.IEEERemainder(radians, MathF.Tau);
    }
}
