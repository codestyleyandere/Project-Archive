namespace Sirus.Core.Memory;

public interface IProcessMemory : IDisposable
{
    int Pid { get; }
    bool IsAlive { get; }
    nuint MainModuleBase { get; }
    int MainModuleSize { get; }
    byte[] ReadBytes(nuint address, int length);
    T Read<T>(nuint address) where T : unmanaged;
    nuint ReadPointer(nuint address);
    bool TryRead<T>(nuint address, out T value) where T : unmanaged;
}
