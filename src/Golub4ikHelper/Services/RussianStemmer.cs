using System;
using System.Text.RegularExpressions;

namespace Golub4ikHelper.Services;

/// <summary>
/// Реализация алгоритма стемминга Портера для русского языка.
/// Находит основу слова (лемму), позволяя матчить слова в любых падежах, числах и склонениях
/// ("оружие", "оружия", "оружием", "оружии" -> "оружи").
/// </summary>
public static class RussianStemmer
{
    private static readonly Regex VOWEL = new(@"[аеиоуыэюя]", RegexOptions.Compiled);
    private static readonly Regex PERFECTIVEGROUND = new(@"((ив|ивши|ившись|ыв|ывши|ывшись)|((?<=[ая])(в|вши|вшись)))$", RegexOptions.Compiled);
    private static readonly Regex REFLEXIVE = new(@"(с[яь])$", RegexOptions.Compiled);
    private static readonly Regex ADJECTIVE = new(@"(ее|ие|ые|ое|ими|ыми|ей|ий|ый|ой|ем|им|ым|ом|его|ого|ему|ому|их|ых|ую|юю|ая|яя|ою|ею)$", RegexOptions.Compiled);
    private static readonly Regex PARTICIPLE = new(@"(((ивш|ывш|ующ)|((?<=[ая])(ем|нн|вш|ющ|щ))))$", RegexOptions.Compiled);
    private static readonly Regex VERB = new(@"((ила|ыла|ена|ейте|уйте|ите|или|ыли|ей|уй|ил|ыл|им|ым|ен|ило|ыло|ено|ят|ует|уют|ит|ыт|ены|ить|ыть|ишь|ую|ю)|((?<=[ая])(ла|на|ете|йте|ли|й|л|ем|н|ло|но|ет|ют|ны|ть|ешь|нно)))$", RegexOptions.Compiled);
    private static readonly Regex NOUN = new(@"(а|ев|ов|ие|ье|е|иями|ями|ами|еи|ии|и|ией|ей|ой|ий|й|иям|ям|ием|ем|ам|ом|о|у|ах|иях|ях|ы|ь|ию|ью|ю|ия|ья|я)$", RegexOptions.Compiled);
    private static readonly Regex RVRE = new(@"^(.*?[аеиоуыэюя])(.*)$", RegexOptions.Compiled);
    private static readonly Regex DERIVATIONAL = new(@".*[^аеиоуыэюя]+[аеиоуыэюя]+[^аеиоуыэюя]+([аеиоуыэюя]+.+)$", RegexOptions.Compiled);
    private static readonly Regex SUPERLATIVE = new(@"(ейш|ейше)$", RegexOptions.Compiled);
    private static readonly Regex I = new(@"и$", RegexOptions.Compiled);
    private static readonly Regex P = new(@"ь$", RegexOptions.Compiled);
    private static readonly Regex NN = new(@"нн$", RegexOptions.Compiled);

    public static string Stem(string word)
    {
        if (string.IsNullOrWhiteSpace(word)) return string.Empty;

        word = word.ToLowerInvariant().Replace('ё', 'е').Trim();

        // Пропускаем короткие слова (до 3 символов) и числа
        if (word.Length <= 3 || double.TryParse(word.Replace(',', '.'), out _))
        {
            return word;
        }

        var m = RVRE.Match(word);
        if (!m.Success) return word;

        string head = m.Groups[1].Value;
        string rv = m.Groups[2].Value;

        if (string.IsNullOrEmpty(rv)) return word;

        // Шаг 1: Стемминг глаголов, деепричастий, прилагательных
        string match = PERFECTIVEGROUND.Match(rv).Value;
        if (!string.IsNullOrEmpty(match))
        {
            rv = PERFECTIVEGROUND.Replace(rv, "");
        }
        else
        {
            match = REFLEXIVE.Match(rv).Value;
            if (!string.IsNullOrEmpty(match))
            {
                rv = REFLEXIVE.Replace(rv, "");
            }

            match = ADJECTIVE.Match(rv).Value;
            if (!string.IsNullOrEmpty(match))
            {
                rv = ADJECTIVE.Replace(rv, "");
                match = PARTICIPLE.Match(rv).Value;
                if (!string.IsNullOrEmpty(match))
                {
                    rv = PARTICIPLE.Replace(rv, "");
                }
            }
            else
            {
                match = VERB.Match(rv).Value;
                if (!string.IsNullOrEmpty(match))
                {
                    rv = VERB.Replace(rv, "");
                }
                else
                {
                    match = NOUN.Match(rv).Value;
                    if (!string.IsNullOrEmpty(match))
                    {
                        rv = NOUN.Replace(rv, "");
                    }
                }
            }
        }

        // Шаг 2: Удаление буквы 'и' на конце
        rv = I.Replace(rv, "");

        // Шаг 3: Удаление суффиксов
        var mDer = DERIVATIONAL.Match(rv);
        if (mDer.Success)
        {
            rv = DERIVATIONAL.Replace(rv, "");
        }

        // Шаг 4: Суперлатив, 'нн', 'ь'
        rv = SUPERLATIVE.Replace(rv, "");
        rv = NN.Replace(rv, "н");
        rv = P.Replace(rv, "");

        return head + rv;
    }
}
