using System.Buffers.Binary;
using Sirus.Core.Hid;
using Sirus.Core.Model;

namespace Sirus.Core.Input;

/// <summary>Encodes sample events exclusively for the in-process serial bench.</summary>
public sealed class HidSerialSink(HidChannel transport) : IInputSink
{
    private readonly SequenceCounter _counter = new();
    private readonly SemaphoreSlim _order = new(1, 1);

    public Task PressAsync(HidKey key, int holdMs, CancellationToken ct)
    {
        InputChecks.Press(key, holdMs);
        var sample = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(sample, key.Id);
        BinaryPrimitives.WriteUInt16LittleEndian(sample.AsSpan(2), (ushort)holdMs);
        return SendAsync(PacketType.PressSample, sample, ct);
    }

    public Task MoveMouseAsync(int dx, int dy, CancellationToken ct)
    {
        var sample = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(sample, dx);
        BinaryPrimitives.WriteInt32LittleEndian(sample.AsSpan(4), dy);
        return SendAsync(PacketType.MotionSample, sample, ct);
    }

    public Task ReleaseAllAsync(CancellationToken ct) => SendAsync(PacketType.ReleaseAll, [], ct);

    private async Task SendAsync(PacketType type, byte[] payload, CancellationToken ct)
    {
        await _order.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var frame = HidProtocol.Encode(type, _counter.Next(), payload);
            await transport.WriteAsync(frame, ct).ConfigureAwait(false);
        }
        finally { _order.Release(); }
    }
}
