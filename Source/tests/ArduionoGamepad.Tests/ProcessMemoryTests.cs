using ArduionoGamepad.Core.Memory;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Границы доступа к собственному буферу текущего теста.</summary>
public sealed class ProcessMemoryTests
{
    /// <summary>Сверяет содержимое копии, принадлежащей тесту.</summary>
    [Fact]
    public void ReadsAnOwnedCopyInTheCurrentProcess()
    {
        byte[] sample = [0x20, 0x10, 0x30, 0xFE, 0xBE, 0xEF, 0xAB, 0xCA];
        using IProcessMemory memory = new ProcessMemory(sample);
        sample[0] = 0;
        Assert.Equal(Environment.ProcessId, memory.Pid);
        Assert.True(memory.IsAlive);
        Assert.Equal(8, memory.MainModuleSize);
        nuint start = memory.MainModuleBase;
        Assert.Equal(0xFE301020u, memory.Read<uint>(start));
        Assert.Equal((nuint)0xFE301020u, memory.ReadPointer(start));
        Assert.True(memory.TryRead(start + 1, out ushort word));
        Assert.Equal(0x3010, word);
        Assert.Equal(new byte[] { 0xAB, 0xCA }, memory.ReadBytes(start + 6, 2));
        Assert.Empty(memory.ReadBytes(start + 8, 0));
    }

    /// <summary>Пустые ссылки и выход за пределы выделенной области отклоняются.</summary>
    [Fact]
    public void RejectsNullPointersAndAllOutOfRangeReads()
    {
        Assert.Throws<ArgumentException>(() => new ProcessMemory(Array.Empty<byte>()));
        using var memory = new ProcessMemory(new byte[4]);
        nuint start = memory.MainModuleBase;
        Assert.Throws<InvalidDataException>(() => memory.ReadPointer(start));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(start, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(start - 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(nuint.MaxValue, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => memory.ReadBytes(start, int.MaxValue));
        Assert.False(memory.TryRead(start + 1, out uint value));
        Assert.Equal(0u, value);
    }

    /// <summary>Большой образец читается целиком, повторное освобождение безопасно.</summary>
    [Fact]
    public void BufferSpansPagesAndDisposalIsIdempotent()
    {
        var sample = new byte[131073];
        new Random(247).NextBytes(sample);
        using var memory = new ProcessMemory(sample);
        Assert.Equal(sample, memory.ReadBytes(memory.MainModuleBase, sample.Length));
        memory.Dispose();
        memory.Dispose();
        Assert.False(memory.IsAlive);
        Assert.False(memory.TryRead<byte>(memory.MainModuleBase, out _));
        Assert.Throws<ObjectDisposedException>(() => memory.Read<byte>(memory.MainModuleBase));
    }
}
