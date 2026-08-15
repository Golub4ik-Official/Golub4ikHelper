using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Golub4ikHelper.Services;

namespace Golub4ikHelper.Converters;

public static class HighlightHelper
{
    private static readonly Brush HighlightBackground = new SolidColorBrush(Color.FromRgb(0x3B, 0x36, 0x6E));
    private static readonly Brush HighlightForeground = new SolidColorBrush(Color.FromRgb(0x81, 0xE6, 0xD9)); // Bright Teal/Cyan glow

    public static readonly DependencyProperty HighlightQueryProperty =
        DependencyProperty.RegisterAttached(
            "HighlightQuery",
            typeof(string),
            typeof(HighlightHelper),
            new PropertyMetadata(string.Empty, OnHighlightChanged));

    public static string GetHighlightQuery(DependencyObject obj) =>
        (string)obj.GetValue(HighlightQueryProperty);

    public static void SetHighlightQuery(DependencyObject obj, string value) =>
        obj.SetValue(HighlightQueryProperty, value);

    public static readonly DependencyProperty SourceTextProperty =
        DependencyProperty.RegisterAttached(
            "SourceText",
            typeof(string),
            typeof(HighlightHelper),
            new PropertyMetadata(string.Empty, OnHighlightChanged));

    public static string GetSourceText(DependencyObject obj) =>
        (string)obj.GetValue(SourceTextProperty);

    public static void SetSourceText(DependencyObject obj, string value) =>
        obj.SetValue(SourceTextProperty, value);

    private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;

        string text = GetSourceText(tb);
        string query = GetHighlightQuery(tb);

        tb.Inlines.Clear();

        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            tb.Inlines.Add(new Run(text));
            return;
        }

        var patterns = BuildHighlightPatterns(query);
        if (patterns.Count == 0)
        {
            tb.Inlines.Add(new Run(text));
            return;
        }

        string combinedRegex = string.Join("|", patterns);
        try
        {
            var matches = Regex.Matches(text, combinedRegex, RegexOptions.IgnoreCase);
            if (matches.Count == 0)
            {
                tb.Inlines.Add(new Run(text));
                return;
            }

            int lastIndex = 0;
            foreach (Match match in matches)
            {
                if (match.Index < lastIndex) continue;

                if (match.Index > lastIndex)
                {
                    string unhighlighted = text.Substring(lastIndex, match.Index - lastIndex);
                    tb.Inlines.Add(new Run(unhighlighted));
                }

                var highlightRun = new Run(match.Value)
                {
                    FontWeight = FontWeights.Bold,
                    Background = HighlightBackground,
                    Foreground = HighlightForeground
                };
                tb.Inlines.Add(highlightRun);

                lastIndex = match.Index + match.Length;
            }

            if (lastIndex < text.Length)
            {
                tb.Inlines.Add(new Run(text.Substring(lastIndex)));
            }
        }
        catch
        {
            tb.Inlines.Add(new Run(text));
        }
    }

    private static List<string> BuildHighlightPatterns(string query)
    {
        var variants = KeyboardLayoutFixer.GetQueryVariants(query);
        var searchTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var v in variants)
        {
            var matches = Regex.Matches(v, @"[\p{L}\d.]+");
            foreach (Match m in matches)
            {
                string token = m.Value.Trim();
                if (token.Length >= 2)
                {
                    searchTokens.Add(token);
                    string stem = RussianStemmer.Stem(token);
                    if (!string.IsNullOrEmpty(stem) && stem.Length >= 3)
                    {
                        searchTokens.Add(stem);
                    }
                }
            }
        }

        return searchTokens
            .OrderByDescending(t => t.Length)
            .Select(t => Regex.Escape(t))
            .ToList();
    }
}
