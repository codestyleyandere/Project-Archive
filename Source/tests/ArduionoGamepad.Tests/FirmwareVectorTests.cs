using ArduionoGamepad.Core.Hid;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Согласованность двух реализаций разбора учебных данных.</summary>
public sealed class FirmwareVectorTests
{
    /// <summary>Сверяет примеры пакетов с контрольными данными теста AVR.</summary>
    [Theory]
    [InlineData(PacketType.Heartbeat, 0x1234, 0, "535201013412009E98")]
    [InlineData(PacketType.PressSample, 0x1235, 4, "535201023512040102030475D4")]
    [InlineData(PacketType.MotionSample, 0x1236, 8, "535201033612080102030405060708EF89")]
    [InlineData(PacketType.ReleaseAll, 0x1237, 0, "535201043712008B7D")]
    [InlineData(PacketType.Acknowledgement, 0x1238, 0, "535201053812000E27")]
    public void MatchesTheAvrParserFixtures(PacketType type, int sequence, int size, string expected)
    {
        var payload = Enumerable.Range(1, size).Select(i => (byte)i).ToArray();
        Assert.Equal(expected, Convert.ToHexString(HidProtocol.Encode(type, (ushort)sequence, payload)));
    }
}
