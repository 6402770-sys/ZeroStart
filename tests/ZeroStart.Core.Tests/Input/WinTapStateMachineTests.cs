using FluentAssertions;
using ZeroStart.Core.Input;

namespace ZeroStart.Core.Tests.Input;

public class WinTapStateMachineTests
{
    private const ushort L = WinTapStateMachine.VkLWin;
    private const ushort R = WinTapStateMachine.VkRWin;
    private const ushort E = 0x45;
    private const ushort Shift = 0x10;
    private const ushort Mask = 0xE8;

    private readonly WinTapStateMachine _sm = new();

    private (WinTapAction Action, bool Fired) Key(ushort vk, bool down, bool own = false)
    {
        var a = _sm.OnKey(vk, down, own, out bool fired);
        return (a, fired);
    }

    [Fact]
    public void SoloTap_Fires_AndInjectsMask()
    {
        Key(L, true).Should().Be((WinTapAction.Pass, false));
        Key(L, false).Should().Be((WinTapAction.PassAndInjectMask, true));
    }

    [Fact]
    public void RightWin_SoloTap_Fires()
    {
        Key(R, true);
        Key(R, false).Fired.Should().BeTrue();
    }

    [Fact]
    public void WinPlusE_DoesNotFire()
    {
        Key(L, true);
        Key(E, true).Action.Should().Be(WinTapAction.Pass);
        Key(E, false);
        Key(L, false).Should().Be((WinTapAction.Pass, false));
    }

    [Fact]
    public void WinHeldWithRepeats_ThenRelease_Fires()
    {
        Key(L, true);
        for (int i = 0; i < 10; i++) Key(L, true).Fired.Should().BeFalse();
        Key(L, false).Should().Be((WinTapAction.PassAndInjectMask, true));
    }

    [Fact]
    public void WinPlusShift_ModifierOnly_DoesNotFire()
    {
        Key(L, true);
        Key(Shift, true);
        Key(Shift, false);
        Key(L, false).Fired.Should().BeFalse();
    }

    [Fact]
    public void OwnInjectedMask_IsIgnored()
    {
        Key(L, true);
        Key(Mask, true, own: true).Should().Be((WinTapAction.Pass, false));
        Key(Mask, false, own: true).Should().Be((WinTapAction.Pass, false));
        Key(L, false).Should().Be((WinTapAction.PassAndInjectMask, true));
    }

    [Fact]
    public void OwnInjectedWinKey_DoesNotAffectState()
    {
        Key(L, true, own: true);
        Key(L, false, own: true).Fired.Should().BeFalse();
        Key(E, true);
        Key(L, true);
        Key(L, false).Fired.Should().BeTrue();
    }

    [Fact]
    public void Disabled_NeverFires()
    {
        _sm.Enabled = false;
        Key(L, true);
        Key(L, false).Should().Be((WinTapAction.Pass, false));
    }

    [Fact]
    public void Disabled_MidHold_DoesNotFireWhenReEnabledBeforeRelease()
    {
        Key(L, true);
        _sm.Enabled = false;
        Key(E, true);
        _sm.Enabled = true;
        Key(L, false).Fired.Should().BeFalse();
    }

    [Fact]
    public void BothWins_FiresOnlyWhenLastReleased()
    {
        Key(L, true);
        Key(R, true);
        Key(L, false).Fired.Should().BeFalse();
        Key(R, false).Should().Be((WinTapAction.PassAndInjectMask, true));
    }

    [Fact]
    public void BothWins_WithComboInBetween_DoesNotFire()
    {
        Key(L, true);
        Key(R, true);
        Key(E, true);
        Key(R, false);
        Key(L, false).Fired.Should().BeFalse();
    }

    [Fact]
    public void KeyUpOfOtherKeyAfterWinUp_DoesNotMatter()
    {
        Key(E, true);
        Key(L, true);
        Key(L, false).Fired.Should().BeTrue();
        Key(E, false).Should().Be((WinTapAction.Pass, false));
    }

    [Fact]
    public void KeyDownBeforeWin_DoesNotMarkCombo()
    {
        Key(Shift, true);
        Key(L, true);
        Key(L, false).Fired.Should().BeTrue();
    }

    [Fact]
    public void WinUpWithoutDown_IsIgnored()
    {
        Key(L, false).Should().Be((WinTapAction.Pass, false));
    }

    [Fact]
    public void TwoConsecutiveTaps_BothFire_ComboDoesNotLeak()
    {
        Key(L, true); Key(E, true); Key(E, false); Key(L, false);
        Key(L, true);
        Key(L, false).Fired.Should().BeTrue();
        Key(L, true);
        Key(L, false).Fired.Should().BeTrue();
    }

    [Fact]
    public void LostWinUp_AfterLock_NextTapStillFires()
    {
        // Win+L: el Win-up ocurre en el escritorio seguro y el hook nunca lo ve.
        _sm.OnKey(L, true, false, 1000, out _);
        _sm.OnKey(0x4C, true, false, 1100, out _);
        // Mucho después, el usuario vuelve y toca Win.
        _sm.OnKey(L, true, false, 60_000, out _);
        _sm.OnKey(L, false, false, 60_080, out bool fired).Should().Be(WinTapAction.PassAndInjectMask);
        fired.Should().BeTrue();
    }

    [Fact]
    public void HeldWinWithRepeats_IsNotStale()
    {
        uint t = 1000;
        _sm.OnKey(L, true, false, t, out _);
        _sm.OnKey(E, true, false, t += 200, out _);
        for (int i = 0; i < 40; i++) _sm.OnKey(L, true, false, t += 33, out _);
        _sm.OnKey(L, false, false, t += 33, out bool fired);
        fired.Should().BeFalse();
    }
}
