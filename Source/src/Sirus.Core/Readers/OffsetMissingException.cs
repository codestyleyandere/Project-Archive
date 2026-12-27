namespace Sirus.Core.Readers;

public sealed class OffsetMissingException(string name, string detail)
    : InvalidOperationException($"Нет подтверждённого смещения «{name}». {detail}")
{
    public string EntryName { get; } = name;
}
