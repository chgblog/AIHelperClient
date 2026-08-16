using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace AIHelper.Services
{
    /// <summary>
    /// Lightweight Markdown renderer for chat messages. It deliberately builds
    /// WPF text elements directly, avoiding a WebView and its per-token layout cost.
    /// </summary>
    public static class MarkdownRenderer
    {
        private static readonly Regex Heading = new Regex(@"^\s*(#{1,6})\s+(.+?)\s*$", RegexOptions.Compiled);
        private static readonly Regex UnorderedItem = new Regex(@"^\s*[-*+]\s+(.+?)\s*$", RegexOptions.Compiled);
        private static readonly Regex OrderedItem = new Regex(@"^\s*(\d+)[.)]\s+(.+?)\s*$", RegexOptions.Compiled);
        private static readonly Regex Inline = new Regex(
            @"(\*\*|__)(.+?)\1|(\*|_)(.+?)\3|`([^`]+)`|\[([^\]]+)\]\(([^)]+)\)",
            RegexOptions.Compiled);

        public static FlowDocument Render(string markdown)
        {
            var document = new FlowDocument
            {
                PagePadding = new Thickness(0),
                Background = Brushes.Transparent,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(224, 224, 224))
            };

            var text = (markdown ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = text.Split(new[] { '\n' });
            var inCodeBlock = false;
            var code = new System.Text.StringBuilder();

            foreach (var line in lines)
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    if (inCodeBlock)
                    {
                        AddCodeBlock(document, code.ToString());
                        code.Clear();
                    }
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                if (inCodeBlock)
                {
                    code.AppendLine(line);
                    continue;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    document.Blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 8) });
                    continue;
                }

                var heading = Heading.Match(line);
                if (heading.Success)
                {
                    var level = heading.Groups[1].Value.Length;
                    var paragraph = CreateParagraph(0, level == 1 ? 10 : 6);
                    paragraph.FontSize = Math.Max(15, 22 - (level - 1) * 2);
                    paragraph.FontWeight = FontWeights.SemiBold;
                    AppendInline(paragraph, heading.Groups[2].Value);
                    document.Blocks.Add(paragraph);
                    continue;
                }

                var unordered = UnorderedItem.Match(line);
                if (unordered.Success)
                {
                    var paragraph = CreateParagraph(18, 3);
                    paragraph.Inlines.Add(new Run("• ") { Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250)) });
                    AppendInline(paragraph, unordered.Groups[1].Value);
                    document.Blocks.Add(paragraph);
                    continue;
                }

                var ordered = OrderedItem.Match(line);
                if (ordered.Success)
                {
                    var paragraph = CreateParagraph(18, 3);
                    paragraph.Inlines.Add(new Run(ordered.Groups[1].Value + ". ")
                    {
                        Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250))
                    });
                    AppendInline(paragraph, ordered.Groups[2].Value);
                    document.Blocks.Add(paragraph);
                    continue;
                }

                if (line.TrimStart().StartsWith(">", StringComparison.Ordinal))
                {
                    var paragraph = CreateParagraph(12, 5);
                    paragraph.BorderBrush = new SolidColorBrush(Color.FromRgb(124, 58, 237));
                    paragraph.BorderThickness = new Thickness(3, 0, 0, 0);
                    paragraph.Padding = new Thickness(10, 0, 0, 0);
                    AppendInline(paragraph, line.TrimStart().Substring(1).TrimStart());
                    document.Blocks.Add(paragraph);
                    continue;
                }

                var normal = CreateParagraph(0, 5);
                AppendInline(normal, line);
                document.Blocks.Add(normal);
            }

            if (inCodeBlock && code.Length > 0) AddCodeBlock(document, code.ToString());
            if (document.Blocks.Count == 0) document.Blocks.Add(new Paragraph());
            return document;
        }

        private static Paragraph CreateParagraph(double left, double bottom)
        {
            return new Paragraph { Margin = new Thickness(left, 0, 0, bottom), LineHeight = 20 };
        }

        private static void AddCodeBlock(FlowDocument document, string code)
        {
            var paragraph = new Paragraph
            {
                Margin = new Thickness(0, 4, 0, 9),
                Padding = new Thickness(10, 8, 10, 8),
                Background = new SolidColorBrush(Color.FromRgb(22, 22, 34)),
                Foreground = new SolidColorBrush(Color.FromRgb(210, 210, 220)),
                FontFamily = new FontFamily("Consolas"),
                LineHeight = 18
            };
            paragraph.Inlines.Add(new Run(code.TrimEnd('\r', '\n')));
            document.Blocks.Add(paragraph);
        }

        private static void AppendInline(Paragraph paragraph, string text)
        {
            var position = 0;
            foreach (Match match in Inline.Matches(text ?? string.Empty))
            {
                if (match.Index > position) paragraph.Inlines.Add(new Run(text.Substring(position, match.Index - position)));

                if (match.Groups[1].Success)
                {
                    paragraph.Inlines.Add(new Run(match.Groups[2].Value) { FontWeight = FontWeights.Bold });
                }
                else if (match.Groups[3].Success)
                {
                    paragraph.Inlines.Add(new Run(match.Groups[4].Value) { FontStyle = FontStyles.Italic });
                }
                else if (match.Groups[5].Success)
                {
                    paragraph.Inlines.Add(new Run(match.Groups[5].Value)
                    {
                        FontFamily = new FontFamily("Consolas"),
                        Background = new SolidColorBrush(Color.FromRgb(45, 45, 65))
                    });
                }
                else if (match.Groups[6].Success)
                {
                    paragraph.Inlines.Add(new Run(match.Groups[6].Value)
                    {
                        Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
                        TextDecorations = System.Windows.TextDecorations.Underline
                    });
                }
                position = match.Index + match.Length;
            }
            if (position < (text ?? string.Empty).Length)
                paragraph.Inlines.Add(new Run(text.Substring(position)));
        }
    }
}
