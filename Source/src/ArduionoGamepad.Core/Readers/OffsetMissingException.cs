namespace ArduionoGamepad.Core.Readers;

// Явная причина остановки диагностики. Отсутствующую запись каталога нельзя заменять нулём.

/// <summary>Явное отсутствие подтверждённого значения. Заполнять его нулём или догадкой нельзя.</summary>
public sealed class OffsetMissingException(string name, string detail)
    : InvalidOperationException($"Нет подтверждённого смещения «{name}». {detail}")
{
    /// <summary>Ключ отсутствующей записи для диагностики ошибки.</summary>
    public string EntryName { get; } = name;
}
