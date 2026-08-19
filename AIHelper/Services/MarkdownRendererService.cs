// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AIHelper.Services
{
    public static class MarkdownRendererService
    {
        private static readonly SolidColorBrush TextColor = new SolidColorBrush(Color.FromRgb(243, 244, 246));
        private static readonly SolidColorBrush MutedColor = new SolidColorBrush(Color.FromRgb(156, 163, 175));
        private static readonly SolidColorBrush AccentColor = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        private static readonly SolidColorBrush CodeBg = new SolidColorBrush(Color.FromRgb(22, 24, 29));
        private static readonly SolidColorBrush CodeBorder = new SolidColorBrush(Color.FromRgb(46, 51, 61));
        private static readonly SolidColorBrush InlineCodeBg = new SolidColorBrush(Color.FromRgb(39, 43, 50));
        private static readonly SolidColorBrush QuoteBg = new SolidColorBrush(Color.FromRgb(30, 34, 40));
        private static readonly SolidColorBrush QuoteBorder = new SolidColorBrush(Color.FromRgb(59, 130, 246));

        static MarkdownRendererService()
        {
            TextColor.Freeze();
            MutedColor.Freeze();
            AccentColor.Freeze();
            CodeBg.Freeze();
            CodeBorder.Freeze();
            InlineCodeBg.Freeze();
            QuoteBg.Freeze();
            QuoteBorder.Freeze();
        }

        public static UIElement RenderMarkdown(string markdown, bool isUser = false)
        {
            var rootPanel = new StackPanel
            {
                Orientation = Orientation.Vertical
            };

            if (string.IsNullOrEmpty(markdown))
            {
                return rootPanel;
            }

            if (isUser)
            {
                var tb = new TextBlock
                {
                    Text = markdown,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14.5,
                    LineHeight = 22,
                    Foreground = TextColor,
                    FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif")
                };
                rootPanel.Children.Add(tb);
                return rootPanel;
            }

            // Check for <think> ... </think> tags
            var remainingText = markdown;
            var thinkRegex = new Regex(@"<think>([\s\S]*?)(?:</think>|$)", RegexOptions.IgnoreCase);
            var thinkMatch = thinkRegex.Match(remainingText);
            if (thinkMatch.Success)
            {
                var thinkContent = thinkMatch.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(thinkContent))
                {
                    rootPanel.Children.Add(CreateThinkingBlock(thinkContent));
                }
                remainingText = remainingText.Substring(thinkMatch.Index + thinkMatch.Length).TrimStart();
            }

            // Split into code blocks and normal markdown segments
            var codeBlockRegex = new Regex(@"```([a-zA-Z0-9_\-#\+]*)\r?\n([\s\S]*?)(?:```|$)", RegexOptions.Multiline);
            int lastPos = 0;

            foreach (Match match in codeBlockRegex.Matches(remainingText))
            {
                if (match.Index > lastPos)
                {
                    var textSegment = remainingText.Substring(lastPos, match.Index - lastPos);
                    RenderTextSegment(rootPanel, textSegment);
                }

                var lang = match.Groups[1].Value.Trim();
                var code = match.Groups[2].Value;
                rootPanel.Children.Add(CreateCodeBlock(lang, code));

                lastPos = match.Index + match.Length;
            }

            if (lastPos < remainingText.Length)
            {
                var tailSegment = remainingText.Substring(lastPos);
                RenderTextSegment(rootPanel, tailSegment);
            }

            return rootPanel;
        }

        private static UIElement CreateThinkingBlock(string thinkText)
        {
            var expander = new Expander
            {
                Header = "💭 思考过程",
                IsExpanded = false,
                Foreground = MutedColor,
                Background = QuoteBg,
                BorderBrush = CodeBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 10),
                Padding = new Thickness(10, 8, 10, 8),
                FontWeight = FontWeights.Medium
            };

            var tb = new TextBlock
            {
                Text = thinkText,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                LineHeight = 20,
                Foreground = MutedColor,
                Margin = new Thickness(6, 6, 6, 2),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI, sans-serif")
            };

            expander.Content = tb;
            return expander;
        }

        private static void RenderTextSegment(StackPanel container, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            var inList = false;

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                var trimmed = line.Trim();

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    inList = false;
                    continue;
                }

                // Headings
                if (trimmed.StartsWith("#"))
                {
                    var level = 0;
                    while (level < trimmed.Length && trimmed[level] == '#') level++;
                    var headingText = trimmed.Substring(level).Trim();

                    var headingBlock = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, level == 1 ? 12 : 8, 0, 6),
                        Foreground = TextColor,
                        FontWeight = FontWeights.Bold
                    };

                    headingBlock.FontSize = level switch
                    {
                        1 => 20,
                        2 => 17,
                        3 => 15.5,
                        _ => 14.5
                    };

                    AddFormattedInlines(headingBlock, headingText);
                    container.Children.Add(headingBlock);
                    continue;
                }

                // Blockquote
                if (trimmed.StartsWith(">"))
                {
                    var quoteText = trimmed.Substring(1).Trim();
                    var quoteBorder = new Border
                    {
                        Background = QuoteBg,
                        BorderBrush = QuoteBorder,
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(0, 4, 0, 6),
                        CornerRadius = new CornerRadius(0, 4, 4, 0)
                    };
                    var quoteTb = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = MutedColor,
                        FontSize = 13.5,
                        LineHeight = 20,
                        FontStyle = FontStyles.Italic
                    };
                    AddFormattedInlines(quoteTb, quoteText);
                    quoteBorder.Child = quoteTb;
                    container.Children.Add(quoteBorder);
                    continue;
                }

                // Bullet List
                if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
                {
                    var itemText = trimmed.Substring(2).Trim();
                    var listPanel = new DockPanel
                    {
                        Margin = new Thickness(10, inList ? 2 : 4, 0, 2)
                    };
                    var bullet = new TextBlock
                    {
                        Text = "•",
                        Foreground = AccentColor,
                        FontSize = 15,
                        Margin = new Thickness(0, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Top
                    };
                    DockPanel.SetDock(bullet, Dock.Left);
                    listPanel.Children.Add(bullet);

                    var itemTb = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = TextColor,
                        FontSize = 14,
                        LineHeight = 21
                    };
                    AddFormattedInlines(itemTb, itemText);
                    listPanel.Children.Add(itemTb);

                    container.Children.Add(listPanel);
                    inList = true;
                    continue;
                }

                // Numbered List
                var numMatch = Regex.Match(trimmed, @"^(\d+)\.\s+(.*)$");
                if (numMatch.Success)
                {
                    var num = numMatch.Groups[1].Value;
                    var itemText = numMatch.Groups[2].Value;

                    var listPanel = new DockPanel
                    {
                        Margin = new Thickness(10, inList ? 2 : 4, 0, 2)
                    };
                    var numTb = new TextBlock
                    {
                        Text = num + ".",
                        Foreground = AccentColor,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 13,
                        Width = 22,
                        Margin = new Thickness(0, 1, 6, 0),
                        VerticalAlignment = VerticalAlignment.Top
                    };
                    DockPanel.SetDock(numTb, Dock.Left);
                    listPanel.Children.Add(numTb);

                    var itemTb = new TextBlock
                    {
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = TextColor,
                        FontSize = 14,
                        LineHeight = 21
                    };
                    AddFormattedInlines(itemTb, itemText);
                    listPanel.Children.Add(itemTb);

                    container.Children.Add(listPanel);
                    inList = true;
                    continue;
                }

                // Normal Paragraph line
                inList = false;
                var paraBlock = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 4),
                    FontSize = 14,
                    LineHeight = 22,
                    Foreground = TextColor
                };
                AddFormattedInlines(paraBlock, line);
                container.Children.Add(paraBlock);
            }
        }

        private static void AddFormattedInlines(TextBlock textBlock, string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            // Pattern for: `inline code` or **bold** or *italic*
            var tokenRegex = new Regex(@"(`[^`]+`|\*\*[^*]+\*\*|\*[^*]+\*)");
            int lastPos = 0;

            foreach (Match match in tokenRegex.Matches(text))
            {
                if (match.Index > lastPos)
                {
                    var plainText = text.Substring(lastPos, match.Index - lastPos);
                    textBlock.Inlines.Add(new Run(plainText));
                }

                var token = match.Value;
                if (token.StartsWith("`") && token.EndsWith("`") && token.Length >= 2)
                {
                    var codeContent = token.Substring(1, token.Length - 2);
                    var border = new Border
                    {
                        Background = InlineCodeBg,
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(4, 1, 4, 1),
                        Margin = new Thickness(2, 0, 2, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var run = new TextBlock
                    {
                        Text = codeContent,
                        Foreground = AccentColor,
                        FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                        FontSize = 13
                    };
                    border.Child = run;
                    textBlock.Inlines.Add(new InlineUIContainer(border));
                }
                else if (token.StartsWith("**") && token.EndsWith("**") && token.Length >= 4)
                {
                    var boldContent = token.Substring(2, token.Length - 4);
                    textBlock.Inlines.Add(new Bold(new Run(boldContent)));
                }
                else if (token.StartsWith("*") && token.EndsWith("*") && token.Length >= 2)
                {
                    var italicContent = token.Substring(1, token.Length - 2);
                    textBlock.Inlines.Add(new Italic(new Run(italicContent)));
                }

                lastPos = match.Index + match.Length;
            }

            if (lastPos < text.Length)
            {
                var tail = text.Substring(lastPos);
                textBlock.Inlines.Add(new Run(tail));
            }
        }

        private static UIElement CreateCodeBlock(string language, string code)
        {
            var codeContainer = new Border
            {
                Background = CodeBg,
                BorderBrush = CodeBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 8, 0, 8),
                SnapsToDevicePixels = true
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header Bar
            var headerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(28, 31, 38)),
                CornerRadius = new CornerRadius(6, 6, 0, 0),
                Padding = new Thickness(12, 6, 10, 6),
                BorderBrush = CodeBorder,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var langLabel = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(language) ? "Code" : language.ToLowerInvariant(),
                Foreground = MutedColor,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Cascadia Code, Consolas, monospace")
            };
            Grid.SetColumn(langLabel, 0);
            headerGrid.Children.Add(langLabel);

            var copyBtn = new Button
            {
                Content = "复制",
                FontSize = 12,
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = Brushes.Transparent,
                Foreground = MutedColor,
                BorderThickness = new Thickness(0)
            };

            var cleanCode = code.TrimEnd('\r', '\n');
            copyBtn.Click += (s, e) =>
            {
                try
                {
                    ClipboardService.SetText(cleanCode);
                    copyBtn.Content = "✓ 已复制";
                    copyBtn.Foreground = AccentColor;

                    var timer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromSeconds(2)
                    };
                    timer.Tick += (ts, te) =>
                    {
                        copyBtn.Content = "复制";
                        copyBtn.Foreground = MutedColor;
                        timer.Stop();
                    };
                    timer.Start();
                }
                catch
                {
                    // ignore clipboard lock
                }
            };
            Grid.SetColumn(copyBtn, 1);
            headerGrid.Children.Add(copyBtn);

            headerBorder.Child = headerGrid;
            Grid.SetRow(headerBorder, 0);
            grid.Children.Add(headerBorder);

            // Code Content Box
            var textBox = new TextBox
            {
                Text = cleanCode,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                TextWrapping = TextWrapping.NoWrap,
                AcceptsReturn = true,
                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New, monospace"),
                FontSize = 13,
                Foreground = TextColor,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(12, 10, 12, 10),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CaretBrush = Brushes.White,
                SelectionBrush = new SolidColorBrush(Color.FromRgb(30, 64, 175))
            };
            Grid.SetRow(textBox, 1);
            grid.Children.Add(textBox);

            codeContainer.Child = grid;
            return codeContainer;
        }
    }
}
