using System.Collections.Generic;
using System.Text;

namespace Golub4ikHelper.Services;

public static class KeyboardLayoutFixer
{
    private const string EnChars = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?";
    private const string RuChars = "ёйцукенгшщзхъфывапролджэячсмитьбю.ЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,";

    private static readonly Dictionary<char, char> EnToRu = new();
    private static readonly Dictionary<char, char> RuToEn = new();

    static KeyboardLayoutFixer()
    {
        for (int i = 0; i < EnChars.Length && i < RuChars.Length; i++)
        {
            EnToRu[EnChars[i]] = RuChars[i];
            RuToEn[RuChars[i]] = EnChars[i];
        }
    }

    public static string ToRussianLayout(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            sb.Append(EnToRu.TryGetValue(c, out var ru) ? ru : c);
        }
        return sb.ToString();
    }

    public static string ToEnglishLayout(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            sb.Append(RuToEn.TryGetValue(c, out var en) ? en : c);
        }
        return sb.ToString();
    }

    public static List<string> GetQueryVariants(string query)
    {
        var variants = new List<string>();
        if (string.IsNullOrWhiteSpace(query)) return variants;

        var clean = query.Trim();
        variants.Add(clean);

        var ru = ToRussianLayout(clean);
        if (!string.Equals(ru, clean, System.StringComparison.OrdinalIgnoreCase))
        {
            variants.Add(ru);
        }

        var en = ToEnglishLayout(clean);
        if (!string.Equals(en, clean, System.StringComparison.OrdinalIgnoreCase) && !variants.Contains(en))
        {
            variants.Add(en);
        }

        return variants;
    }
}
