using System.Runtime.InteropServices;
using Xunit;

namespace Sirus.Tests;

public sealed class PlatformTests
{
    [Fact]
    public void RunsOnWindowsX64WithDotNet8()
    {
        Assert.True(OperatingSystem.IsWindows());
        Assert.Equal(Architecture.X64, RuntimeInformation.ProcessArchitecture);
        Assert.Equal(8, Environment.Version.Major);
    }
}
