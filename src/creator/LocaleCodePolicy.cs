using System;

namespace CreatorToolkit;

internal static class LocaleCodePolicy
{
    internal const string ConfigFileName = "language.cfg";
    internal const string ConfigPrefix = "language=";
    internal static readonly string[] CycleCodes = { null, "en", "ru", "de", "fr", "es", "pt", "zh", "ja", "ko" };

    internal static string SupportedLanguage(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        // Extract the language from a game or OS locale code (such as en-GB or zh-Hans).
        string language = code.Trim().Replace('_', '-').Split('-', 2)[0].ToLowerInvariant();
        return language is "en" or "zh" or "ru" or "fr" or "de" or "es" or "pt" or "ja" or "ko"
            ? language
            : null;
    }

    internal static string NextCycleCode(string currentOverride)
    {
        string normalized = SupportedLanguage(currentOverride);
        int index = Array.IndexOf(CycleCodes, normalized);
        return CycleCodes[(index + 1) % CycleCodes.Length];
    }

    internal static string CycleLabel(string currentOverride, string activeLanguage)
    {
        string active = (string.IsNullOrEmpty(activeLanguage) ? "en" : activeLanguage).ToUpperInvariant();
        bool russian = string.Equals(activeLanguage, "ru", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(currentOverride))
            return (russian ? "Авто · " : "Auto · ") + active;
        string chosen = (SupportedLanguage(currentOverride) ?? currentOverride).ToUpperInvariant();
        return (russian ? "Язык · " : "Lang · ") + chosen;
    }

    internal static string ParsePreference(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (!line.StartsWith(ConfigPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            string val = line.Substring(ConfigPrefix.Length).Trim();
            if (string.Equals(val, "auto", StringComparison.OrdinalIgnoreCase)) return null;
            return SupportedLanguage(val);
        }
        return null;
    }

    internal static string FormatPreference(string code)
    {
        string normalized = SupportedLanguage(code);
        return "# Language: auto, en, ru, de, fr, es, pt, zh, ja, ko\n" + ConfigPrefix + (normalized ?? "auto") + "\n";
    }
}
