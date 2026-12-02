using System.Collections.Generic;
using System.Linq;

namespace Voica;

/// <summary>What the capture dialog should tell the person.</summary>
public enum CaptureHint { None, NeedMainKey, NeedModifier, NeedSecondKey }

/// <summary>One step of capturing: what to show, and the binding once it is complete.</summary>
public readonly record struct CaptureStep(string Preview, HotkeyBinding? Result, CaptureHint Hint, bool Cancel);

/// <summary>
/// Turns raw key events (from a low-level hook, so Windows shortcuts like Win+Space reach it) into a hotkey:
/// modifiers + a key commit on the key press; modifiers alone (Ctrl+Win) or a dedicated single key (Right Ctrl)
/// commit when everything is released. Esc cancels.
/// </summary>
public sealed class HotkeyCapture
{
    private readonly HashSet<int> _held = new();
    private readonly HashSet<int> _peak = new();
    private bool _mainPressed;

    public CaptureStep OnKey(int vk, bool down)
    {
        if (down && vk == HotkeyBinding.VK_ESCAPE) return new CaptureStep("", null, CaptureHint.None, Cancel: true);

        if (HotkeyBinding.IsModifierVk(vk))
        {
            if (down)
            {
                _held.Add(vk);
                _peak.Add(vk);
                return new CaptureStep(Preview(_peak), null, CaptureHint.NeedMainKey, false);
            }
            _held.Remove(vk);
            if (_held.Count > 0) return new CaptureStep(Preview(_peak), null, CaptureHint.NeedMainKey, false);

            var peak = _peak.ToList();
            bool mainWas = _mainPressed;
            _peak.Clear();
            _mainPressed = false;
            if (mainWas || peak.Count == 0) return new CaptureStep("", null, CaptureHint.None, false);

            if (peak.Count == 1)
            {
                var bare = new HotkeyBinding { MainVk = peak[0] };
                return bare.IsValid()
                    ? new CaptureStep(bare.DisplayName(), bare, CaptureHint.None, false)
                    : new CaptureStep(HotkeyBinding.KeyName(peak[0]), null, CaptureHint.NeedSecondKey, false);
            }
            var chord = FromModifiers(peak, mainVk: 0);
            return chord.IsValid()
                ? new CaptureStep(chord.DisplayName(), chord, CaptureHint.None, false)
                : new CaptureStep(chord.DisplayName(), null, CaptureHint.NeedSecondKey, false);
        }

        if (!down) return new CaptureStep(Preview(_peak), null, CaptureHint.None, false);
        _mainPressed = true;
        var binding = FromModifiers(_held, vk);
        return binding.IsValid()
            ? new CaptureStep(binding.DisplayName(), binding, CaptureHint.None, false)
            : new CaptureStep(binding.DisplayName(), null, CaptureHint.NeedModifier, false);
    }

    private static HotkeyBinding FromModifiers(IEnumerable<int> mods, int mainVk)
    {
        var set = mods.ToHashSet();
        return new HotkeyBinding
        {
            Ctrl = set.Contains(HotkeyBinding.VK_LCONTROL) || set.Contains(HotkeyBinding.VK_RCONTROL),
            Alt = set.Contains(HotkeyBinding.VK_LMENU) || set.Contains(HotkeyBinding.VK_RMENU),
            Shift = set.Contains(HotkeyBinding.VK_LSHIFT) || set.Contains(HotkeyBinding.VK_RSHIFT),
            Win = set.Contains(HotkeyBinding.VK_LWIN) || set.Contains(HotkeyBinding.VK_RWIN),
            MainVk = mainVk,
        };
    }

    private static string Preview(IEnumerable<int> mods)
    {
        var b = FromModifiers(mods, mainVk: 0);
        var parts = new List<string>();
        if (b.Ctrl) parts.Add(HotkeyBinding.GermanNames ? "Strg" : "Ctrl");
        if (b.Alt) parts.Add("Alt");
        if (b.Shift) parts.Add(HotkeyBinding.GermanNames ? "Umschalt" : "Shift");
        if (b.Win) parts.Add("Win");
        parts.Add("…");
        return string.Join("+", parts);
    }
}
