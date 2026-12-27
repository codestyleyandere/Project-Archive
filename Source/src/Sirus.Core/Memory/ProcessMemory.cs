using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Sirus.Core.Memory;

/// <summary>
/// Local test module. Only the supplied private copy belongs to the address space
/// of this reader. It cannot select another PID or inspect arbitrary process data.
/// </summary>
public sealed class ProcessMemory : IProcessMemory
{
    private readonly byte[] _module;
    private readonly SafeProcessHandle _self;

    public int Pid { get; } = Environment.ProcessId;
    public bool IsAlive => !_self.IsClosed && !_self.IsInvalid;
    public nuint MainModuleBase { get; }
    public int MainModuleSize => _module.Length;

    public ProcessMemory(ReadOnlySpan<byte> module)
    {
        if (module.IsEmpty)
            throw new ArgumentException("Пустой тестовый модуль.", nameof(module));

        _module = GC.AllocateArray<byte>(module.Length, pinned: true);
        module.CopyTo(_module);
        MainModuleBase = (nuint)Marshal.UnsafeAddrOfPinnedArrayElement(_module, 0);
        _self = OpenProcess(QueryInformation | VmRead, false, Environment.ProcessId);
        if (_self.IsInvalid)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public byte[] ReadBytes(nuint address, int length)
    {
        ObjectDisposedException.ThrowIf(!IsAlive, this);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (address < MainModuleBase || address - MainModuleBase > (nuint)MainModuleSize ||
            (nuint)length > (nuint)MainModuleSize - (address - MainModuleBase))
            throw new ArgumentOutOfRangeException(nameof(address), "Чтение за пределами тестового модуля.");
        if (length == 0)
            return [];

        var bytes = new byte[length];
        // The only readable range is our own pinned copy. A request may span regions.
        for (int done = 0; done < length;)
        {
            nuint cursor = address + (nuint)done;
            if (VirtualQueryEx(_self, cursor, out var region, (nuint)Unsafe.SizeOf<MemoryRegion>()) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (region.State != Committed || (region.Protect & (Guard | NoAccess)) != 0 ||
                cursor < region.Base || cursor - region.Base >= region.Size)
                throw new IOException("Недоступный участок тестового модуля.");

            nuint available = region.Size - (cursor - region.Base);
            int chunk = (int)Math.Min(available, (nuint)(length - done));
            if (!ReadProcessMemory(_self, cursor, ref bytes[done], (nuint)chunk, out nuint copied))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (copied != (nuint)chunk)
                throw new EndOfStreamException("Неполное чтение буфера.");
            done += chunk;
        }

        GC.KeepAlive(_module);
        return bytes;
    }

    public T Read<T>(nuint address) where T : unmanaged =>
        MemoryMarshal.Read<T>(ReadBytes(address, Unsafe.SizeOf<T>()));

    public nuint ReadPointer(nuint address)
    {
        uint pointer = Read<uint>(address);
        return pointer != 0 ? pointer : throw new InvalidDataException("Нулевой указатель.");
    }

    public bool TryRead<T>(nuint address, out T value) where T : unmanaged
    {
        try
        {
            value = Read<T>(address);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or Win32Exception or
                                      IOException or ObjectDisposedException)
        {
            value = default;
            return false;
        }
    }

    public void Dispose() => _self.Dispose();

    private const uint QueryInformation = 0x0400, VmRead = 0x0010;
    private const uint Committed = 0x1000, Guard = 0x0100, NoAccess = 0x0001;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryRegion
    {
        public nuint Base, AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint Size;
        public uint State, Protect, Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint VirtualQueryEx(SafeProcessHandle self, nuint address,
        out MemoryRegion region, nuint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(SafeProcessHandle self, nuint address,
        ref byte buffer, nuint length, out nuint copied);
}
