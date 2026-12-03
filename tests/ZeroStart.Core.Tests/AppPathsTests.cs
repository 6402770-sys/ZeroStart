using FluentAssertions;
using ZeroStart.Core;

namespace ZeroStart.Core.Tests;

public class AppPathsTests
{
    [Fact]
    public void Root_EndsWithZeroStart()
    {
        AppPaths.Root.Should().EndWith("ZeroStart");
    }
}
