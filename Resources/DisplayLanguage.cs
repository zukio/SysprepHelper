using System;
using System.Globalization;

namespace SysprepHelper.Resources;

internal static class DisplayLanguage
{
    internal static CultureInfo Select(CultureInfo windowsLanguage, string[] arguments)
    {
        var selected = windowsLanguage;
#if DEBUG
        for (var index = 0; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            string? language = null;
            if (argument.Equals("--lang", StringComparison.OrdinalIgnoreCase) && index + 1 < arguments.Length)
            {
                language = arguments[++index];
            }
            else if (argument.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))
            {
                language = argument["--lang=".Length..];
            }

            if (!string.IsNullOrWhiteSpace(language))
            {
                try
                {
                    selected = CultureInfo.GetCultureInfo(language);
                }
                catch (CultureNotFoundException)
                {
                    selected = CultureInfo.GetCultureInfo("en");
                }
            }
        }
#endif
        return CultureInfo.GetCultureInfo(selected.TwoLetterISOLanguageName == "ja" ? "ja-JP" : "en-US");
    }
}
