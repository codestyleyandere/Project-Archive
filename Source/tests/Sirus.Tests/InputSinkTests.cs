using System.Buffers.Binary;
using Sirus.Core.Hid;
using Sirus.Core.Input;
using Sirus.Core.Model;
using Sirus.Core.Serial;
using Xunit;

namespace Sirus.Tests;

public sealed class InputSinkTests
{
    private static readonly HidKey Marker = new(1000);

    [Fact]
    public async Task SamplesKeepOrderingAndSignedMotion()
    {
        await using var transport = new HidChannel();
        await transport.OpenAsync(SerialTransport.LoopbackPort, 115200, default);
        IInputSink sink = new HidSerialSink(transport);
        await sink.PressAsync(Marker, 300, default);
        await sink.MoveMouseAsync(-12, 17, default);
        await sink.ReleaseAllAsync(default);

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        Frame first = HidProtocol.Decode(await transport.ReadFrameAsync(limit.Token));
        Frame second = HidProtocol.Decode(await transport.ReadFrameAsync(limit.Token));
        Frame third = HidProtocol.Decode(await transport.ReadFrameAsync(limit.Token));
        Assert.Equal(PacketType.PressSample, first.Type);
        Assert.Equal(Marker.Id, BinaryPrimitives.ReadUInt16LittleEndian(first.Payload.AsSpan()));
        Assert.Equal(300, BinaryPrimitives.ReadUInt16LittleEndian(first.Payload.AsSpan()[2..]));
        Assert.Equal(PacketType.MotionSample, second.Type);
        Assert.Equal(-12, BinaryPrimitives.ReadInt32LittleEndian(second.Payload.AsSpan()));
        Assert.Equal(17, BinaryPrimitives.ReadInt32LittleEndian(second.Payload.AsSpan()[4..]));
        Assert.Equal(PacketType.ReleaseAll, third.Type);
        Assert.Equal((0, 1, 2), ((int)first.Sequence, (int)second.Sequence, (int)third.Sequence));
    }

    [Fact]
    public async Task CancellationReleasesAndPreservesBoundedHistory()
    {
        var sink = new SimulatedSink(capacity: 2);
        using var source = new CancellationTokenSource();
        var holding = sink.PressAsync(Marker, 60000, source.Token);
        Assert.Equal(1, sink.HeldCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sink.PressAsync(Marker, 10, default));
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => holding);
        Assert.Equal(0, sink.HeldCount);
        await sink.MoveMouseAsync(3, -8, default);
        Assert.Collection(sink.History,
            x => Assert.Equal(SampleKind.Release, x.Kind),
            x => Assert.Equal(new InputSample(SampleKind.Motion, Dx: 3, Dy: -8), x));
    }

    [Fact]
    public async Task ReleaseAllHandlesCancelledShutdownAndImmediateReuse()
    {
        var sink = new SimulatedSink();
        var first = sink.PressAsync(Marker, 60000, default);
        var other = sink.PressAsync(new HidKey(2), 60000, default);
        await sink.ReleaseAllAsync(new CancellationToken(true));
        var again = sink.PressAsync(Marker, 60000, default);
        await Task.WhenAll(first, other).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(1, sink.HeldCount);
        await sink.ReleaseAllAsync(default);
        await again.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, sink.HeldCount);
    }

    [Fact]
    public async Task SuccessfulHoldEndsAndInvalidEventsAreNotRecorded()
    {
        var sink = new SimulatedSink();
        await sink.PressAsync(Marker, 1, default).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, sink.HeldCount);
        Assert.Equal(SampleKind.Release, sink.History[^1].Kind);
        await using var channel = new HidChannel();
        foreach (IInputSink output in new IInputSink[] { sink, new HidSerialSink(channel) })
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => output.PressAsync(default, 5, default));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => output.PressAsync(Marker, 0, default));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => output.PressAsync(Marker, 65536, default));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                output.MoveMouseAsync(1, 1, new CancellationToken(true)));
        }
        Assert.Equal(2, sink.History.Count);
    }
}
