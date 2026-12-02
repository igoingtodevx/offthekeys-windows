using System.Collections.Generic;

namespace Voica;

/// <summary>What one real key event means for the dictation hotkey.</summary>
public enum KeySignal { None, Press, Release, Other, PromoteHandsFree }

/// <summary>
/// The router's answer for one key event: <see cref="Swallow"/> hides it from Windows and every app;
/// <see cref="MaskRelease"/> means "this is a Win/Alt release after a hotkey — swallow it and send a masked
/// release instead", so Windows does not read it as a lone Win tap (Start menu) or Alt tap (menu bar).
/// </summary>
public readonly record struct RouteResult(bool Swallow, KeySignal Signal, bool MaskRelease)
{
    public static readonly RouteResult Pass = new(false, KeySignal.None, false);
}

/// <summary>
/// Pure decision logic behind the low-level keyboard hook, for all three binding shapes:
/// <list type="bullet">
/// <item><b>Bare key</b> (Right Ctrl, Right Alt, CapsLock…): Right Ctrl is only watched, the others are swallowed.</item>
/// <item><b>Combination</b> (Win+Space, Alt+Space, Ctrl+Shift+Space): the main key is swallowed while the modifiers are held.</item>
/// <item><b>Modifier chord</b> (Ctrl+Win, Wispr Flow's default): pressed when exactly those modifiers are down and
/// nothing else was typed; Space while held promotes to hands-free (Ctrl+Win+Space), any other key makes it a shortcut.</item>
/// </list>
/// Fed only with real (not injected) key events, in order.
/// </summary>
public sealed class HotkeyRouter
{
    public HotkeyBinding Binding { get; set; } = HotkeyBinding.Default;

    private readonly HashSet<int> _held = new();   // modifier VKs currently down (left/right exact)
    private bool _engaged;          // the hotkey is currently pressed
    private bool _mainSwallowed;    // combination: the current main-key press is ours
    private bool _spaceSwallowed;   // chord: Space was taken for hands-free
    private bool _maskArmed;        // a hotkey with Win/Alt fired: mask the next Win/Alt release
    private bool _typed;            // chord: a normal key was pressed since the modifiers went down

    public void Reset()
    {
        _held.Clear();
        _engaged = _mainSwallowed = _spaceSwallowed = _maskArmed = _typed = false;
    }

    public RouteResult OnKey(int vk, bool down)
    {
        var b = Binding;
        if (HotkeyBinding.IsModifierVk(vk)) return OnModifier(vk, down, b);

        if (b.IsChord)
        {
            if (vk == HotkeyBinding.VK_SPACE && !down && _spaceSwallowed)
            {
                _spaceSwallowed = false;
                return new RouteResult(true, KeySignal.None, false);
            }
            if (_engaged && down)
            {
                if (vk == HotkeyBinding.VK_SPACE)
                {
                    _spaceSwallowed = true;
                    return new RouteResult(true, KeySignal.PromoteHandsFree, false);
                }
                return new RouteResult(false, KeySignal.Other, false);
            }
            // Only a key typed WHILE a modifier is held (Ctrl+C, then Win) rules the chord out. Plain typing
            // with no modifier down must not: _typed is only cleared on a modifier release, so it would block
            // the next Ctrl+Win press (1.1.0: the first tap of a double tap after typing was lost).
            if (down && _held.Count > 0) _typed = true;
            return RouteResult.Pass;
        }

        if (vk == b.MainVk)
            return b.HasModifiers ? OnComboMain(down, b) : OnBare(down, !b.IsPassThrough);

        return down && _engaged ? new RouteResult(false, KeySignal.Other, false) : RouteResult.Pass;
    }

    private RouteResult OnBare(bool down, bool swallow)
    {
        if (down)
        {
            if (_engaged) return new RouteResult(swallow, KeySignal.None, false);   // auto-repeat
            _engaged = true;
            return new RouteResult(swallow, KeySignal.Press, false);
        }
        if (!_engaged) return new RouteResult(swallow, KeySignal.None, false);
        _engaged = false;
        return new RouteResult(swallow, KeySignal.Release, false);
    }

    private RouteResult OnComboMain(bool down, HotkeyBinding b)
    {
        if (down)
        {
            if (_mainSwallowed) return new RouteResult(true, KeySignal.None, false);   // auto-repeat
            if (!ModifiersSatisfied(b)) return RouteResult.Pass;                       // a normal key press
            _mainSwallowed = _engaged = true;
            if (b.Win || b.Alt) _maskArmed = true;
            return new RouteResult(true, KeySignal.Press, false);
        }
        if (!_mainSwallowed) return RouteResult.Pass;
        _mainSwallowed = _engaged = false;
        return new RouteResult(true, KeySignal.Release, false);
    }

    private RouteResult OnModifier(int vk, bool down, HotkeyBinding b)
    {
        bool wasHeld = _held.Contains(vk);
        if (down) _held.Add(vk); else _held.Remove(vk);

        // A bare modifier hotkey (Right Ctrl, Right/Left Alt) is matched by its exact key.
        if (!b.HasModifiers && vk == b.MainVk) return OnBare(down, !b.IsPassThrough);

        RouteResult result = RouteResult.Pass;
        if (b.IsChord)
        {
            if (down)
            {
                if (_engaged) return IsChordModifier(vk, b) ? RouteResult.Pass : new RouteResult(false, KeySignal.Other, false);
                if (!_typed && HeldExactly(b))
                {
                    _engaged = true;
                    if (b.Win || b.Alt) _maskArmed = true;
                    return new RouteResult(false, KeySignal.Press, false);
                }
                return RouteResult.Pass;
            }
            if (_engaged && IsChordModifier(vk, b))
            {
                _engaged = false;
                result = new RouteResult(false, KeySignal.Release, false);
            }
        }
        else if (down && _engaged && !wasHeld)
        {
            return new RouteResult(false, KeySignal.Other, false);   // e.g. Right Ctrl, then Shift
        }

        if (!down)
        {
            if (_maskArmed && IsWinOrAlt(vk))
            {
                result = result with { Swallow = true, MaskRelease = true };
                if (!AnyWinOrAltHeld()) _maskArmed = false;
            }
            if (_held.Count == 0) _typed = false;
        }
        return result;
    }

    private bool Has(int left, int right) => _held.Contains(left) || _held.Contains(right);
    private bool CtrlHeld => Has(HotkeyBinding.VK_LCONTROL, HotkeyBinding.VK_RCONTROL);
    private bool AltHeld => Has(HotkeyBinding.VK_LMENU, HotkeyBinding.VK_RMENU);
    private bool ShiftHeld => Has(HotkeyBinding.VK_LSHIFT, HotkeyBinding.VK_RSHIFT);
    private bool WinHeld => Has(HotkeyBinding.VK_LWIN, HotkeyBinding.VK_RWIN);

    private bool ModifiersSatisfied(HotkeyBinding b) =>
        (!b.Ctrl || CtrlHeld) && (!b.Alt || AltHeld) && (!b.Shift || ShiftHeld) && (!b.Win || WinHeld);

    private bool HeldExactly(HotkeyBinding b) =>
        CtrlHeld == b.Ctrl && AltHeld == b.Alt && ShiftHeld == b.Shift && WinHeld == b.Win;

    private static bool IsChordModifier(int vk, HotkeyBinding b) => vk switch
    {
        HotkeyBinding.VK_LCONTROL or HotkeyBinding.VK_RCONTROL => b.Ctrl,
        HotkeyBinding.VK_LMENU or HotkeyBinding.VK_RMENU => b.Alt,
        HotkeyBinding.VK_LSHIFT or HotkeyBinding.VK_RSHIFT => b.Shift,
        HotkeyBinding.VK_LWIN or HotkeyBinding.VK_RWIN => b.Win,
        _ => false,
    };

    private static bool IsWinOrAlt(int vk) =>
        vk is HotkeyBinding.VK_LWIN or HotkeyBinding.VK_RWIN or HotkeyBinding.VK_LMENU or HotkeyBinding.VK_RMENU;

    private bool AnyWinOrAltHeld() => WinHeld || AltHeld;
}
