using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Golub4ikHelper.Services;

public static class MarkdownFormatter
{
    private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(0x81, 0x8C, 0xF8));
    private static readonly Brush TextPrimaryBrush = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
    private static readonly Brush TextSecondaryBrush = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));
    private static readonly Brush SanctionBrush = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly Brush NoteBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));

    public static void RenderMarkdownToTextBlock(string markdown, TextBlock textBlock)
    {
        textBlock.Inlines.Clear();
        if (string.IsNullOrWhiteSpace(markdown)) return;

        var lines = markdown.Replace("\r", "").Split('\n');

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd();

            if (string.IsNullOrWhiteSpace(line))
            {
                if (i > 0 && i < lines.Length - 1)
                {
                    textBlock.Inlines.Add(new LineBreak());
                }
                continue;
            }

            // Headers: # Header 1, ## Header 2, ### Header 3
            if (line.StartsWith("### ") || line.StartsWith("## ") || line.StartsWith("# "))
            {
                string headerText = line.TrimStart('#', ' ').Trim();
                var headerRun = new Run(headerText)
                {
                    FontWeight = FontWeights.Bold,
                    FontSize = 13.5,
                    Foreground = AccentBrush
                };
                textBlock.Inlines.Add(headerRun);
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // List items: * item, - item, • item, 1. item
            var listMatch = Regex.Match(line, @"^(\s*)([\*\-•]|\d+\.)\s+(.*)$");
            if (listMatch.Success)
            {
                string indent = listMatch.Groups[1].Value;
                string bullet = listMatch.Groups[2].Value;
                string content = listMatch.Groups[3].Value;

                // Pretty bullet
                string displayBullet = Regex.IsMatch(bullet, @"\d+\.") ? bullet : "•";
                textBlock.Inlines.Add(new Run($"{indent} {displayBullet} ")
                {
                    FontWeight = FontWeights.Bold,
                    Foreground = AccentBrush
                });

                AppendFormattedInlineText(content, textBlock);
                textBlock.Inlines.Add(new LineBreak());
                continue;
            }

            // Normal paragraph line
            AppendFormattedInlineText(line, textBlock);
            if (i < lines.Length - 1)
            {
                textBlock.Inlines.Add(new LineBreak());
            }
        }
    }

    private static void AppendFormattedInlineText(string text, TextBlock textBlock)
    {
        // Parse **bold**, *italic*, `code`, and keywords
        var tokens = Regex.Split(text, @"(\*\*.*?\*\*|\*.*?\*|`.*?`)");

        foreach (var token in tokens)
        {
            if (string.IsNullOrEmpty(token)) continue;

            if (token.StartsWith("**") && token.EndsWith("**") && token.Length >= 4)
            {
                string inner = token.Substring(2, token.Length - 4);
                textBlock.Inlines.Add(new Bold(new Run(inner)
                {
                    Foreground = TextPrimaryBrush
                }));
            }
            else if (token.StartsWith("*") && token.EndsWith("*") && token.Length >= 2)
            {
                string inner = token.Substring(1, token.Length - 2);
                textBlock.Inlines.Add(new Italic(new Run(inner)
                {
                    Foreground = TextSecondaryBrush
                }));
            }
            else if (token.StartsWith("`") && token.EndsWith("`") && token.Length >= 2)
            {
                string inner = token.Substring(1, token.Length - 2);
                textBlock.Inlines.Add(new Run($" {inner} ")
                {
                    Background = new SolidColorBrush(Color.FromRgb(0x28, 0x2C, 0x3D)),
                    Foreground = AccentBrush,
                    FontFamily = new FontFamily("Consolas, monospace")
                });
            }
            else
            {
                // Check if text has "Статья ...", "Наказание:", "Примечание:"
                textBlock.Inlines.Add(new Run(token)
                {
                    Foreground = TextPrimaryBrush
                });
            }
        }
    }

    public static string StripMarkdownForGameChat(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return string.Empty;

        string result = markdown.Replace("\r", "");

        // Remove headers
        result = Regex.Replace(result, @"^#{1,6}\s+", "", RegexOptions.Multiline);

        // Replace bold **text** and __text__ with text
        result = Regex.Replace(result, @"\*\*(.*?)\*\*", "$1");
        result = Regex.Replace(result, @"__(.*?)__", "$1");

        // Replace italic *text* and _text_ with text
        result = Regex.Replace(result, @"\*(.*?)\*", "$1");
        result = Regex.Replace(result, @"_(.*?)_", "$1");

        // Replace inline code `code`
        result = Regex.Replace(result, @"`(.*?)`", "$1");

        // Replace markdown bullets with clean bullet
        result = Regex.Replace(result, @"^\s*[\*\-]\s+", "• ", RegexOptions.Multiline);

        // Normalize multiple blank lines
        result = Regex.Replace(result, @"\n{3,}", "\n\n");

        return result.Trim();
    }
}
