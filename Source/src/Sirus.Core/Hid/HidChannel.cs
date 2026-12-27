using Sirus.Core.Serial;

namespace Sirus.Core.Hid;

/// <summary>Supplies the bench frame format to the protocol-independent transport.</summary>
public sealed class HidChannel : SerialTransport
{
    public HidChannel() { }
    internal HidChannel(Func<Stream> connect) : base(connect) { }

    private protected override int HeaderSize => HidProtocol.HeaderSize;
    private protected override int MaxFrameSize => HidProtocol.MaxFrameSize;
    private protected override int FrameLength(ReadOnlySpan<byte> header) => HidProtocol.GetFrameLength(header);
    private protected override void Validate(ReadOnlySpan<byte> frame) => HidProtocol.Decode(frame);
}
