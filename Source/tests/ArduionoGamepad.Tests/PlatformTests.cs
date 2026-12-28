using System.Runtime.InteropServices;
using Xunit;

namespace ArduionoGamepad.Tests;

/// <summary>Базовые требования к среде тестирования.</summary>
public sealed class PlatformTests
{
    /// <summary>Подтверждает запуск в Windows x64 под .NET 8.</summary>
    [Fact]
    public void RunsOnWindowsX64WithDotNet8()
    {
        Assert.True(OperatingSystem.IsWindows());
        Assert.Equal(Architecture.X64, RuntimeInformation.ProcessArchitecture);
        Assert.Equal(8, Environment.Version.Major);
    }
}
