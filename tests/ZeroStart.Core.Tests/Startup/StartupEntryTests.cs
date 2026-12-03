using FluentAssertions;
using ZeroStart.Core.Startup;

namespace ZeroStart.Core.Tests.Startup;

public sealed class StartupEntryTests
{
    private const string Exe = @"C:\Apps\ZeroStart\ZeroStart.App.exe";

    [Fact]
    public void BuildCommand_QuotesPath_AndAddsBackground() =>
        StartupEntry.BuildCommand(Exe).Should().Be("\"C:\\Apps\\ZeroStart\\ZeroStart.App.exe\" --background");

    [Fact]
    public void Enabled_Missing_Writes() => StartupEntry.Decide(null, Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Enabled_SameValue_DoesNothing() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe), Exe, true).Should().Be(StartupAction.None);

    [Fact]
    public void Enabled_SameValueDifferentCase_DoesNothing() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe).ToUpperInvariant(), Exe, true).Should().Be(StartupAction.None);

    [Fact]
    public void Enabled_OtherPath_Updates() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(@"D:\old\ZeroStart.App.exe"), Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Enabled_WithoutBackgroundArg_Updates() =>
        StartupEntry.Decide($"\"{Exe}\"", Exe, true).Should().Be(StartupAction.Write);

    [Fact]
    public void Disabled_Existing_Deletes() =>
        StartupEntry.Decide(StartupEntry.BuildCommand(Exe), Exe, false).Should().Be(StartupAction.Delete);

    [Fact]
    public void Disabled_Missing_DoesNothing() => StartupEntry.Decide(null, Exe, false).Should().Be(StartupAction.None);
}
