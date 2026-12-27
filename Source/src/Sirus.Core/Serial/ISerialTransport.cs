namespace Sirus.Core.Serial;

public interface ISerialTransport
{
    bool IsOpen { get; }
    Task OpenAsync(string port, int baud, CancellationToken ct);
    Task WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken ct);
    Task<byte[]> ReadFrameAsync(CancellationToken ct);
}
