namespace Voica;

/// <summary>Small delivery rules for inserting the dictation (pure, tested).</summary>
public static class DeliveryText
{
    /// <summary>
    /// Appends one space so the next dictation does not glue onto this one ("Satz eins.Satz zwei."). Nothing is
    /// added when the text is empty or already ends in whitespace, or when the setting is off.
    /// </summary>
    public static string WithTrailingSpace(string text, bool enabled) =>
        enabled && text.Length > 0 && !char.IsWhiteSpace(text[^1]) ? text + " " : text;

    /// <summary>
    /// Whether the dictation stays in the clipboard: by choice, or because the target window runs as
    /// administrator — Windows does not let a normal program paste there, so the clipboard is the only way in.
    /// </summary>
    public static bool MustKeepInClipboard(bool keepSetting, bool targetElevated) => keepSetting || targetElevated;
}
