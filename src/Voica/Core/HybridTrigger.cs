using System;

namespace Voica;

/// <summary>What the hotkey asks the dictation to do.</summary>
public enum TriggerAction { None, BeginCapture, Finish, Cancel, BeginHandsFree }

/// <summary>
/// "Hold + double tap" on one key, like Wispr Flow: hold to talk (release sends), double tap for hands-free
/// (the next tap sends). Recording starts on the press itself so no first word is lost; a press shorter than
/// <see cref="TapMax"/> was a tap and its capture is thrown away. Any other key pressed while the hotkey is
/// held makes it a shortcut (Right Ctrl+C), never a dictation. Pure logic, fed by <see cref="HotkeyManager"/>.
/// </summary>
public sealed class HybridTrigger
{
    /// <summary>A press released sooner than this is a tap, not a hold.</summary>
    public static readonly TimeSpan TapMax = TimeSpan.FromMilliseconds(250);
    /// <summary>Two presses at most this far apart (press to press) are a double tap.</summary>
    public static readonly TimeSpan DoubleTapWindow = TimeSpan.FromMilliseconds(400);

    private bool _down;
    private TimeSpan _pressStart;
    private TimeSpan? _lastTapStart;
    private bool _combo;
    private bool _startedHandsFree;
    private bool _pressInHandsFree;

    /// <summary>True while a hands-free dictation runs (started by a double tap).</summary>
    public bool HandsFree { get; private set; }

    public TriggerAction KeyDown(TimeSpan now)
    {
        if (_down) return TriggerAction.None;   // auto-repeat while held
        _down = true;
        _combo = false;
        _pressStart = now;

        if (HandsFree)
        {
            _pressInHandsFree = true;
            return TriggerAction.None;
        }
        if (_lastTapStart is { } tap && now - tap <= DoubleTapWindow)
        {
            _lastTapStart = null;
            HandsFree = true;
            _startedHandsFree = true;
            return TriggerAction.BeginHandsFree;
        }
        return TriggerAction.BeginCapture;
    }

    public TriggerAction KeyUp(TimeSpan now)
    {
        if (!_down) return TriggerAction.None;
        _down = false;

        if (_startedHandsFree)
        {
            _startedHandsFree = false;
            return TriggerAction.None;
        }
        if (_pressInHandsFree)
        {
            _pressInHandsFree = false;
            if (_combo) return TriggerAction.None;
            HandsFree = false;
            return TriggerAction.Finish;
        }
        if (_combo) return TriggerAction.None;
        if (now - _pressStart >= TapMax)
        {
            _lastTapStart = null;
            return TriggerAction.Finish;
        }
        _lastTapStart = _pressStart;
        return TriggerAction.Cancel;
    }

    /// <summary>Another key went down while the hotkey is held.</summary>
    public TriggerAction OtherKeyDown()
    {
        if (!_down || _combo) return TriggerAction.None;
        _combo = true;
        if (_startedHandsFree)
        {
            // The press that would start hands-free turned out to be a shortcut (tap, then Right Ctrl+C):
            // no dictation at all.
            _startedHandsFree = false;
            HandsFree = false;
            _lastTapStart = null;
            return TriggerAction.Cancel;
        }
        if (HandsFree) return TriggerAction.None;   // Right Ctrl+C must not end a running hands-free dictation
        _lastTapStart = null;
        return TriggerAction.Cancel;
    }

    /// <summary>
    /// Ctrl+Win+Space while held: the running capture becomes hands-free — releasing the keys no longer ends it,
    /// the next press does.
    /// </summary>
    public TriggerAction PromoteHandsFree()
    {
        if (!_down || HandsFree) return TriggerAction.None;
        HandsFree = true;
        _startedHandsFree = true;   // this press's release means nothing
        _lastTapStart = null;
        return TriggerAction.None;
    }

    /// <summary>The dictation refused to start (not idle, no key, no microphone).</summary>
    public void StartRefused()
    {
        // Nothing records, so there is no hands-free dictation to end with the next press.
        _startedHandsFree = false;
        _pressInHandsFree = false;
        HandsFree = false;
        _lastTapStart = null;
        _combo = _down;   // the rest of this press means nothing
    }

    /// <summary>Forgets everything (a dictation was started or stopped some other way, e.g. the bubble).</summary>
    public void Reset()
    {
        _down = false;
        _combo = false;
        _startedHandsFree = false;
        _pressInHandsFree = false;
        _lastTapStart = null;
        HandsFree = false;
    }
}
