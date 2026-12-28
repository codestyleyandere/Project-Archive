using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ArduionoGamepad.Core.Memory;

/// <summary>
/// Стенд читает только собственную копию предоставленного тестового буфера.
/// Выбор чужого процесса и произвольных данных здесь не предусмотрен.
/// </summary>
public sealed class ProcessMemory : IProcessMemory
{
    private readonly byte[] _module;
    private readonly SafeProcessHandle _self;

    /// <summary>Идентификатор ресурса, принадлежащего данному экземпляру диагностики.</summary>
    public int Pid { get; } = Environment.ProcessId;
    /// <summary>Последняя проверка доступности ресурса.</summary>
    public bool IsAlive => !_self.IsClosed && !_self.IsInvalid;
    /// <summary>Метаданные системного модуля для проверки совместимости контракта.</summary>
    public nuint MainModuleBase { get; }
    /// <summary>Длина модуля в байтах для диагностических проверок.</summary>
    public int MainModuleSize => _module.Length;

    /// <summary>Инициализация ресурса операционной системы в рамках диагностического контракта.</summary>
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

    /// <summary>Проверяет полноту результата. В тестах используются собственные выделенные буферы.</summary>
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
        // Читаем только закреплённую копию стенда. Запрос может пересечь границу областей.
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

    /// <summary>Типизированное представление контрольного значения.</summary>
    public T Read<T>(nuint address) where T : unmanaged =>
        MemoryMarshal.Read<T>(ReadBytes(address, Unsafe.SizeOf<T>()));

    /// <summary>Чтение значения формата указателя согласно действующему контракту.</summary>
    public nuint ReadPointer(nuint address)
    {
        uint pointer = Read<uint>(address);
        return pointer != 0 ? pointer : throw new InvalidDataException("Нулевой указатель.");
    }

    /// <summary>При ожидаемой ошибке сообщает об отсутствии значения явным признаком.</summary>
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

    /// <summary>Освобождает системный ресурс. Закрытие не является подтверждением результата проверки.</summary>
    public void Dispose() => _self.Dispose();

    private const uint QueryInformation = 0x0400, VmRead = 0x0010;
    private const uint Committed = 0x1000, Guard = 0x0100, NoAccess = 0x0001;

    /// <summary>Служебная структура совместимости с Windows. Порядок полей определяется платформой.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryRegion
    {
        /// <summary>Адресные поля одной системной записи.</summary>
        public nuint Base, AllocationBase;
        /// <summary>Значение защиты в исходных метаданных.</summary>
        public uint AllocationProtect;
        /// <summary>Служебный идентификатор раздела.</summary>
        public ushort PartitionId;
        /// <summary>Размер области из записи операционной системы.</summary>
        public nuint Size;
        /// <summary>Поля состояния, защиты и типа системной записи.</summary>
        public uint State, Protect, Type;
    }

    // Граница системного вызова. Ошибки обрабатывает управляемая оболочка.
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

    // Системное описание области для контрактных тестов.
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nuint VirtualQueryEx(SafeProcessHandle self, nuint address,
        out MemoryRegion region, nuint size);

    // Низкоуровневая граница Windows. Проверка результата остаётся у вызывающего метода.
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(SafeProcessHandle self, nuint address,
        ref byte buffer, nuint length, out nuint copied);
}
