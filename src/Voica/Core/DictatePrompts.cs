// Portions adapted from Dictate Keyboard 6.4.0, Copyright (C) 2026 DevEmperor (Dictate).
// Dictate-derived portions are licensed under Apache-2.0; original Voica portions remain MIT.
// Modified for Offthekeys (C# port); see LICENSES/Apache-2.0.txt and NOTICE.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Voica;

/// <summary>
/// The transcription prompt exactly as Dictate 6.4.0 builds it for Groq (ported from DictateKeyboard
/// <c>DictatePromptDefaults.kt</c> and <c>CustomWordList.parse</c>, Apache-2.0, see NOTICE): a per-language
/// style sentence that makes Whisper punctuate, the user's custom words appended, and the guard that drops a
/// transcript which is only the style sentence echoed back on silence (Dictate #77).
/// </summary>
public static class DictatePrompts
{
    /// <summary>Whisper reads only the tail of a long prompt; Voica's budget keeps the last 800 characters.</summary>
    public const int PromptCharBudget = 800;

    /// <summary>
    /// Style sentence per Whisper language code, verbatim from Dictate 6.4.0 <c>PUNCTUATION_BY_LANGUAGE</c>
    /// (generated from the Kotlin source, not typed). Each is a greeting plus a thank-you in that language.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> PunctuationByLanguage = new Dictionary<string, string>
    {
        ["yo"] = "Bawo. Ẹ ṣeun púpọ̀.",
        ["yi"] = "שלום עליכם. אַ גרויסן דאַנק.",
        ["uz"] = "Salom. Katta rahmat.",
        ["tk"] = "Salam. Köp sag boluň.",
        ["te"] = "నమస్కారం. చాలా ధన్యవాదాలు.",
        ["tt"] = "Исәнмесез. Зур рәхмәт.",
        ["tg"] = "Салом. Ташаккури зиёд.",
        ["tl"] = "Kumusta. Maraming salamat.",
        ["su"] = "Halo. Hatur nuhun pisan.",
        ["so"] = "Salaan. Aad baad u mahadsan tahay.",
        ["si"] = "ආයුබෝවන්. බොහොම ස්තූතියි.",
        ["ps"] = "سلام. ډېره مننه.",
        ["oc"] = "Bonjorn. Mercé plan.",
        ["no"] = "Hei. Tusen takk.",
        ["mn"] = "Сайн байна уу. Маш их баярлалаа.",
        ["mi"] = "Kia ora. Ngā mihi nui.",
        ["mt"] = "Bonġu. Grazzi ħafna.",
        ["ml"] = "നമസ്കാരം. വളരെ നന്ദി.",
        ["ms"] = "Helo. Terima kasih banyak.",
        ["mg"] = "Salama. Misaotra betsaka.",
        ["lb"] = "Moien. Villmools merci.",
        ["la"] = "Salve. Gratias tibi ago.",
        ["lo"] = "ສະບາຍດີ. ຂອບໃຈຫຼາຍ.",
        ["km"] = "សួស្តី។ អរគុណច្រើន។",
        ["kn"] = "ನಮಸ್ಕಾರ. ತುಂಬಾ ಧನ್ಯವಾದಗಳು.",
        ["jw"] = "Halo. Matur nuwun sanget.",
        ["is"] = "Halló. Kærar þakkir.",
        ["haw"] = "Aloha. Mahalo nui loa.",
        ["ha"] = "Sannu. Na gode sosai.",
        ["ht"] = "Bonjou. Mèsi anpil.",
        ["gu"] = "નમસ્તે. ખૂબ ખૂબ આભાર.",
        ["ka"] = "გამარჯობა. დიდი მადლობა.",
        ["fo"] = "Hey. Túsund takk.",
        ["hr"] = "Bok. Hvala lijepa.",
        ["my"] = "မင်္ဂလာပါ။ ကျေးဇူးအများကြီးတင်ပါတယ်။",
        ["br"] = "Demat. Trugarez vras.",
        ["bs"] = "Zdravo. Hvala vam puno.",
        ["as"] = "নমস্কাৰ। বহুত ধন্যবাদ।",
        ["am"] = "ሰላም። በጣም አመሰግናለሁ።",
        ["af"] = "Hallo. Baie dankie.",
        ["sq"] = "Përshëndetje. Shumë faleminderit.",
        ["ar"] = "مرحباً. شكراً جزيلاً.",
        ["hy"] = "Բարեւ։ Շատ շնորհակալ եմ։",
        ["az"] = "Salam. Çox sağ olun.",
        ["eu"] = "Kaixo. Eskerrik asko.",
        ["be"] = "Прывітанне. Вялікі дзякуй.",
        ["bn"] = "নমস্কার। অসংখ্য ধন্যবাদ।",
        ["bg"] = "Здравейте. Много благодаря.",
        ["yue-cn"] = "你好。多謝晒。",
        ["yue-hk"] = "你好。多謝晒。",
        ["ca"] = "Hola. Moltes gràcies.",
        ["cs"] = "Dobrý den. Mnohokrát děkuji.",
        ["da"] = "Hej. Mange tak.",
        ["nl"] = "Hallo. Hartelijk dank.",
        ["en"] = "Hello. Thank you very much.",
        ["et"] = "Tere. Suur tänu.",
        ["fi"] = "Hei. Kiitos oikein paljon.",
        ["fr"] = "Bonjour. Merci beaucoup.",
        ["gl"] = "Ola. Moitas grazas.",
        ["de"] = "Hallo. Vielen Dank.",
        ["el"] = "Γεια σας. Ευχαριστώ πολύ.",
        ["he"] = "שלום. תודה רבה.",
        ["hi"] = "नमस्ते। बहुत-बहुत धन्यवाद।",
        ["hu"] = "Jó napot. Nagyon köszönöm.",
        ["id"] = "Halo. Terima kasih banyak.",
        ["it"] = "Ciao. Grazie mille.",
        ["ja"] = "こんにちは。どうもありがとうございます。",
        ["kk"] = "Сәлеметсіз бе. Көп рахмет.",
        ["ko"] = "안녕하세요. 정말 감사합니다.",
        ["lv"] = "Sveiki. Liels paldies.",
        ["lt"] = "Sveiki. Labai ačiū.",
        ["mk"] = "Здраво. Многу благодарам.",
        ["zh-cn"] = "你好。非常感谢。",
        ["zh-tw"] = "你好。非常感謝。",
        ["mr"] = "नमस्कार. खूप खूप धन्यवाद.",
        ["ne"] = "नमस्ते। धेरै धेरै धन्यवाद।",
        ["nn"] = "Hei. Tusen takk.",
        ["fa"] = "سلام. خیلی ممنون.",
        ["pl"] = "Dzień dobry. Bardzo dziękuję.",
        ["pt"] = "Olá. Muito obrigado.",
        ["pa"] = "ਸਤ ਸ੍ਰੀ ਅਕਾਲ। ਬਹੁਤ ਬਹੁਤ ਧੰਨਵਾਦ।",
        ["ro"] = "Bună ziua. Mulțumesc foarte mult.",
        ["ru"] = "Здравствуйте. Большое спасибо.",
        ["sr"] = "Здраво. Хвала пуно.",
        ["sk"] = "Dobrý deň. Ďakujem veľmi pekne.",
        ["sl"] = "Pozdravljeni. Najlepša hvala.",
        ["es"] = "Hola. Muchas gracias.",
        ["sw"] = "Habari. Asante sana.",
        ["sv"] = "Hej. Tack så mycket.",
        ["ta"] = "வணக்கம். மிக்க நன்றி.",
        ["th"] = "สวัสดี. ขอบคุณมาก.",
        ["tr"] = "Merhaba. Çok teşekkür ederim.",
        ["uk"] = "Вітаю. Щиро дякую.",
        ["ur"] = "السلام علیکم۔ بہت بہت شکریہ۔",
        ["vi"] = "Xin chào. Cảm ơn rất nhiều.",
        ["cy"] = "Helô. Diolch yn fawr iawn.",
    };

    /// <summary>
    /// The style sentence for a language, or null for automatic detection ("auto"/"detect"), an empty code or
    /// an unknown one. A regional code ("de-AT") falls back to its base language.
    /// </summary>
    public static string? PunctuationPromptFor(string? languageCode)
    {
        if (string.IsNullOrEmpty(languageCode) || languageCode == "detect" || languageCode == "auto") return null;
        var normalized = languageCode.ToLowerInvariant();
        if (PunctuationByLanguage.TryGetValue(normalized, out var prompt)) return prompt;
        int sep = normalized.IndexOf('-');
        if (sep > 0 && PunctuationByLanguage.TryGetValue(normalized[..sep], out var basePrompt)) return basePrompt;
        return null;
    }

    /// <summary>The custom-word list: split at commas and line breaks, trimmed, empties dropped.</summary>
    public static IReadOnlyList<string> ParseCustomWords(string? raw) =>
        (raw ?? string.Empty).Split(new[] { ',', '\n' })
            .Select(w => w.Trim())
            .Where(w => w.Length > 0)
            .ToList();

    /// <summary>
    /// Appends the custom words (joined with ", ") to the style prompt: "&lt;base&gt; &lt;words&gt;", the words alone
    /// without a base, the trimmed base alone without words, null when both are empty.
    /// </summary>
    public static string? AppendCustomWords(string? basePrompt, string? rawWords)
    {
        var words = ParseCustomWords(rawWords);
        var baseClean = string.IsNullOrWhiteSpace(basePrompt) ? null : basePrompt.Trim();
        if (words.Count == 0) return baseClean;
        var glossary = string.Join(", ", words);
        return baseClean is null ? glossary : $"{baseClean} {glossary}";
    }

    /// <summary>The style part of the prompt (Dictate's default selection "predefined"); null on "auto".</summary>
    public static string? StyleBasePrompt(string language) => PunctuationPromptFor(language);

    /// <summary>The <c>prompt</c> field sent to Groq, or null when there is nothing to send.</summary>
    public static string? RequestPrompt(string language, string? vocabulary)
    {
        var prompt = AppendCustomWords(StyleBasePrompt(language), vocabulary);
        if (prompt is null) return null;
        return prompt.Length > PromptCharBudget ? prompt[^PromptCharBudget..] : prompt;
    }

    /// <summary>
    /// True when the transcript is just the style sentence that was sent (Whisper echoes its prompt on silence).
    /// Compared case- and punctuation-insensitively; a little trailing junk still counts, while a real
    /// dictation that merely shares a few words does not (the shorter must be at least 60 % of the longer).
    /// </summary>
    public static bool LooksLikeStylePromptEcho(string transcript, string? sentPrompt)
    {
        var p = NormalizeForEcho(sentPrompt ?? string.Empty);
        var t = NormalizeForEcho(transcript);
        if (p.Length == 0 || t.Length == 0) return false;
        if (t == p) return true;
        var (shorter, longer) = t.Length <= p.Length ? (t, p) : (p, t);
        return longer.Contains(shorter, StringComparison.Ordinal) && shorter.Length >= longer.Length * 6 / 10;
    }

    private static string NormalizeForEcho(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
