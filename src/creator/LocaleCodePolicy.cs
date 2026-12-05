namespace CreatorToolkit;

internal static class LocaleCodePolicy
{
    internal static string SupportedLanguage(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        // Extract the language from a game or OS locale code (such as en-GB or zh-Hans).
        string language = code.Trim().Replace('_', '-').Split('-', 2)[0].ToLowerInvariant();
        return language is "en" or "zh" or "ru" or "fr" or "de" or "es" or "pt" or "ja" or "ko"
            ? language
            : null;
    }
}
