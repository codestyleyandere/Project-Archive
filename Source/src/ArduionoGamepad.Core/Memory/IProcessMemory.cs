namespace ArduionoGamepad.Core.Memory;

// Контракт локального стенда. Проверки выполняются на собственном тестовом буфере приложения.

/// <summary>
/// Граница низкоуровневой диагностики. В автоматических проверках используются собственный процесс и
/// тестовые данные.
/// </summary>
public interface IProcessMemory : IDisposable
{
    /// <summary>Идентификатор объекта диагностического теста.</summary>
    int Pid { get; }
    /// <summary>Признак доступности ресурса в момент проверки, который может измениться.</summary>
    bool IsAlive { get; }
    /// <summary>Служебное свойство контракта диагностики. Не является данными персонажа.</summary>
    nuint MainModuleBase { get; }
    /// <summary>Размер диагностического модуля в байтах.</summary>
    int MainModuleSize { get; }
    /// <summary>Контракт получения полного тестового блока. Частичный результат не считается успешным.</summary>
    byte[] ReadBytes(nuint address, int length);
    /// <summary>Возвращает одно значение договорённого типа для локальной проверки.</summary>
    T Read<T>(nuint address) where T : unmanaged;
    /// <summary>Значение в разрядности, принятой контрактом стенда.</summary>
    nuint ReadPointer(nuint address);
    /// <summary>Позволяет отличить отсутствие результата от допустимого значения по умолчанию.</summary>
    bool TryRead<T>(nuint address, out T value) where T : unmanaged;
}
