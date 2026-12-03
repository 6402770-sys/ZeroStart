using FluentAssertions;
using ZeroStart.Core.Input;

namespace ZeroStart.Core.Tests.Input;

public sealed class HotkeyParseTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Left", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x25)]
    [InlineData("alt+space", HotkeyModifiers.Alt, 0x20)]
    [InlineData(" Win + Shift + F12 ", HotkeyModifiers.Win | HotkeyModifiers.Shift, 0x7B)]
    [InlineData("Ctrl+Alt+K", HotkeyModifiers.Control | HotkeyModifiers.Alt, 'K')]
    [InlineData("Control+9", HotkeyModifiers.Control, '9')]
    [InlineData("Ctrl+F24", HotkeyModifiers.Control, 0x87)]
    [InlineData("Ctrl+PageDown", HotkeyModifiers.Control, 0x22)]
    public void Parses(string text, HotkeyModifiers mods, int vk)
    {
        Hotkey.TryParse(text, out var h).Should().BeTrue();
        h.Modifiers.Should().Be(mods);
        h.Vk.Should().Be((ushort)vk);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Left")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Ctrl+A")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+F0")]
    [InlineData("Ctrl+Foo")]
    [InlineData("Ctrl+?")]
    public void Rejects(string? text) => Hotkey.TryParse(text, out _).Should().BeFalse();

    [Theory]
    [InlineData("Ctrl+Alt+Left")]
    [InlineData("Alt+Space")]
    [InlineData("Ctrl+Alt+Shift+Win+Enter")]
    [InlineData("Shift+F1")]
    [InlineData("Win+Home")]
    [InlineData("Ctrl+End")]
    [InlineData("Alt+PageUp")]
    [InlineData("Ctrl+Up")]
    [InlineData("Ctrl+Down")]
    [InlineData("Ctrl+Right")]
    [InlineData("Ctrl+Z")]
    [InlineData("Ctrl+0")]
    public void RoundTrips(string canonical)
    {
        Hotkey.TryParse(canonical, out var h).Should().BeTrue();
        h.ToString().Should().Be(canonical);
    }

    [Fact]
    public void ToString_NormalizesOrderAndCase()
    {
        Hotkey.TryParse("win+ctrl+left", out var h).Should().BeTrue();
        h.ToString().Should().Be("Ctrl+Win+Left");
    }
}
