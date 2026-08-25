using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Golub4ikHelper.Models;

namespace Golub4ikHelper.Services;

public class SearchResultItem
{
    public Article Article { get; set; }
    public double Score { get; set; }

    public SearchResultItem(Article article, double score)
    {
        Article = article;
        Score = score;
    }
}

public class SearchEngine
{
    private List<Article> _allArticles = new();
    private readonly Dictionary<string, ArticleSearchIndex> _index = new();

    private class ArticleSearchIndex
    {
        public Article Article { get; set; } = null!;
        public string NormalizedNumber { get; set; } = string.Empty;
        public string NormalizedShort { get; set; } = string.Empty;
        public string NormalizedTitle { get; set; } = string.Empty;
        public List<string> TitleTokens { get; set; } = new();
        public HashSet<string> TitleStems { get; set; } = new();
        public HashSet<string> BodyStems { get; set; } = new();
        public HashSet<string> SanctionStems { get; set; } = new();
        public HashSet<string> UserNoteStems { get; set; } = new();
        public string FullNormalizedText { get; set; } = string.Empty;
    }

    public void IndexArticles(IEnumerable<Article> articles)
    {
        _allArticles = articles.ToList();
        _index.Clear();

        foreach (var art in _allArticles)
        {
            var titleTokens = Tokenize(art.Title);
            var idx = new ArticleSearchIndex
            {
                Article = art,
                NormalizedNumber = Normalize(art.Number),
                NormalizedShort = Normalize(art.Short),
                NormalizedTitle = Normalize(art.Title),
                TitleTokens = titleTokens,
                FullNormalizedText = Normalize(art.RawText)
            };

            foreach (var token in titleTokens)
            {
                var stem = RussianStemmer.Stem(token);
                if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.TitleStems.Add(stem);
            }

            foreach (var sb in art.Subblocks)
            {
                foreach (var token in Tokenize(sb.Content))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.BodyStems.Add(stem);
                }
            }

            foreach (var s in art.Sanctions)
            {
                foreach (var token in Tokenize(s))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.SanctionStems.Add(stem);
                }
            }

            foreach (var n in art.Notes)
            {
                foreach (var token in Tokenize(n.Content))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.SanctionStems.Add(stem);
                }
            }

            foreach (var exp in art.Explanations)
            {
                foreach (var token in Tokenize(exp.Content))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.SanctionStems.Add(stem);
                }
            }

            foreach (var exc in art.Exceptions)
            {
                foreach (var token in Tokenize(exc.Content))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.SanctionStems.Add(stem);
                }
            }

            if (!string.IsNullOrWhiteSpace(art.UserNote))
            {
                foreach (var token in Tokenize(art.UserNote))
                {
                    var stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrWhiteSpace(stem) && stem.Length >= 2) idx.UserNoteStems.Add(stem);
                }
            }

            _index[art.Id + "_" + art.Number + "_" + art.Subcategory] = idx;
        }
    }

    public List<Article> Search(string category, string subcategory, string query)
    {
        IEnumerable<Article> candidates = _allArticles;

        if (!string.IsNullOrWhiteSpace(category))
        {
            candidates = candidates.Where(a => string.Equals(a.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(subcategory) && !string.Equals(subcategory, "Все", StringComparison.OrdinalIgnoreCase))
        {
            if (subcategory.Contains("Закладки", StringComparison.OrdinalIgnoreCase))
            {
                candidates = candidates.Where(a => a.IsBookmarked);
            }
            else
            {
                candidates = candidates.Where(a => 
                    string.Equals(a.Subcategory, subcategory, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a.Short, subcategory, StringComparison.OrdinalIgnoreCase)
                );
            }
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return candidates.ToList();
        }

        var queryVariants = KeyboardLayoutFixer.GetQueryVariants(query);
        var scoredList = new List<SearchResultItem>();

        foreach (var art in candidates)
        {
            var key = art.Id + "_" + art.Number + "_" + art.Subcategory;
            if (!_index.TryGetValue(key, out var idx)) continue;

            double maxScore = 0;

            foreach (var variant in queryVariants)
            {
                double score = CalculateScore(idx, variant);
                if (score > maxScore)
                {
                    maxScore = score;
                }
            }

            if (maxScore > 0)
            {
                scoredList.Add(new SearchResultItem(art, maxScore));
            }
        }

        return scoredList
            .OrderByDescending(x => x.Score)
            .Select(x => x.Article)
            .ToList();
    }

    private double CalculateScore(ArticleSearchIndex idx, string query)
    {
        double score = 0;
        string normQuery = Normalize(query);
        var tokens = Tokenize(query);
        if (tokens.Count == 0) return 0;

        // 1. Поиск по точному номеру статьи (например "12.8", "5.8", "1.1.2")
        string numberOnly = Regex.Replace(normQuery, @"[^\d.]", "");
        if (!string.IsNullOrEmpty(numberOnly) && numberOnly.Length >= 2)
        {
            string pureArtNum = Regex.Replace(idx.NormalizedNumber, @"[^\d.]", "");
            if (pureArtNum == numberOnly)
            {
                score += 3000;
            }
            else if (pureArtNum.StartsWith(numberOnly + ".") || pureArtNum == numberOnly)
            {
                score += 2000;
            }
            else if (pureArtNum.Contains(numberOnly))
            {
                score += 800;
            }
        }

        // 2. Поиск по аббревиатуре / коду (например "ук", "ак", "опп")
        if (tokens.Any(t => string.Equals(idx.NormalizedShort, t, StringComparison.OrdinalIgnoreCase)))
        {
            score += 300;
        }

        // 3. Точное вхождение всей строки запроса
        if (idx.NormalizedTitle.Contains(normQuery))
        {
            score += 1500;
        }
        else if (idx.FullNormalizedText.Contains(normQuery))
        {
            score += 400;
        }

        // 4. Поиск по стеммам каждого слова запроса
        int matchedTitleTokens = 0;
        int matchedBodyTokens = 0;

        foreach (var t in tokens)
        {
            if (double.TryParse(t.Replace(',', '.'), out _)) continue;

            string stem = RussianStemmer.Stem(t);
            if (string.IsNullOrWhiteSpace(stem) || stem.Length < 2) continue;

            bool isTitleMatch = idx.TitleStems.Any(ts => MatchStem(ts, stem));

            if (isTitleMatch)
            {
                score += 800;
                matchedTitleTokens++;
            }
            else
            {
                bool isBodyMatch = idx.BodyStems.Any(bs => MatchStem(bs, stem));
                if (isBodyMatch)
                {
                    score += 150;
                    matchedBodyTokens++;
                }
                else if (idx.SanctionStems.Any(ss => MatchStem(ss, stem)))
                {
                    score += 100;
                }
                else if (idx.UserNoteStems.Any(uns => MatchStem(uns, stem)))
                {
                    score += 600;
                    matchedBodyTokens++;
                }
            }
        }

        if (matchedTitleTokens > 0)
        {
            score += Math.Max(0, 100 - idx.TitleTokens.Count * 2);
        }

        if (matchedTitleTokens + matchedBodyTokens >= tokens.Count && tokens.Count > 1)
        {
            score *= 1.5;
        }

        return score;
    }

    private static bool MatchStem(string stem1, string stem2)
    {
        if (string.IsNullOrEmpty(stem1) || string.IsNullOrEmpty(stem2)) return false;
        if (stem1 == stem2) return true;
        if (stem1.Length >= 4 && stem2.Length >= 4)
        {
            return stem1.StartsWith(stem2) || stem2.StartsWith(stem1);
        }
        return false;
    }

    private static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.ToLowerInvariant().Replace('ё', 'е').Trim();
    }

    private static List<string> Tokenize(string text)
    {
        if (string.IsNullOrEmpty(text)) return new List<string>();
        return Regex.Matches(text.ToLowerInvariant().Replace('ё', 'е'), @"[\p{L}\d.]+")
                    .Select(m => m.Value)
                    .Where(v => v.Length > 0)
                    .ToList();
    }
}
