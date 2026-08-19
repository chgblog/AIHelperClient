// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AIHelper.Models;

namespace AIHelper.Views
{
    public partial class ActionPanelControl : UserControl
    {
        private List<ActionItem> _actionItems = new List<ActionItem>();

        public event Action<ActionItem> ActionClicked;
        public event Action<ActionItem, string> ActionSubmitted;

        public List<ActionItem> ActionItems
        {
            get => _actionItems;
            set
            {
                _actionItems = value ?? new List<ActionItem>();
                LoadActions(_actionItems);
            }
        }

        public ActionPanelControl()
        {
            InitializeComponent();
        }

        public void SetContent(string text)
        {
            txtInput.Text = text ?? "";
            txtInput.Focus();
            txtInput.CaretIndex = txtInput.Text.Length;
        }

        public string GetContent()
        {
            return txtInput.Text;
        }

        public void LoadActions(List<ActionItem> actions)
        {
            actionsWrapPanel.Children.Clear();
            _actionItems = actions?.OrderBy(a => a.SortOrder).ToList() ?? new List<ActionItem>();

            for (int i = 0; i < _actionItems.Count; i++)
            {
                var action = _actionItems[i];
                var index = i + 1;

                var btn = new Button
                {
                    Tag = action,
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(12, 7, 12, 7),
                    Cursor = Cursors.Hand
                };

                var stack = new StackPanel { Orientation = Orientation.Horizontal };

                // Number badge
                if (index <= 9)
                {
                    var badge = new Border
                    {
                        Background = (Brush)FindResource("SurfaceSubtle"),
                        BorderBrush = (Brush)FindResource("AppBorder"),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(5, 1, 5, 1),
                        Margin = new Thickness(0, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var badgeText = new TextBlock
                    {
                        Text = index.ToString(),
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = (Brush)FindResource("AppAccent")
                    };
                    badge.Child = badgeText;
                    stack.Children.Add(badge);
                }

                // Icon + Name
                var icon = GetActionIcon(action);
                var text = new TextBlock
                {
                    Text = (string.IsNullOrEmpty(icon) ? "" : icon + " ") + action.Name,
                    FontSize = 13,
                    FontWeight = FontWeights.Medium,
                    Foreground = (Brush)FindResource("AppForeground"),
                    VerticalAlignment = VerticalAlignment.Center
                };
                stack.Children.Add(text);

                btn.Content = stack;
                btn.Click += ActionButton_Click;
                actionsWrapPanel.Children.Add(btn);
            }
        }

        private static string GetActionIcon(ActionItem action)
        {
            if (!string.IsNullOrWhiteSpace(action.Icon)) return action.Icon;
            var name = action.Name ?? "";
            if (name.Contains("翻译")) return "🌐";
            if (name.Contains("润色")) return "✍️";
            if (name.Contains("解释")) return "💡";
            if (name.Contains("总结") || name.Contains("摘要")) return "📑";
            if (name.Contains("代码") || name.Contains("优化")) return "⚡";
            return "✦";
        }

        private void ActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is ActionItem action)
            {
                TriggerAction(action);
            }
        }

        private void TriggerAction(ActionItem action)
        {
            if (action == null) return;
            ActionClicked?.Invoke(action);
            ActionSubmitted?.Invoke(action, txtInput.Text);
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            txtInput.Clear();
            txtInput.Focus();
        }

        private void TxtInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // If Alt+Number is pressed, trigger action
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && e.Key >= Key.D1 && e.Key <= Key.D9)
            {
                int index = e.Key - Key.D1;
                if (index >= 0 && index < _actionItems.Count)
                {
                    e.Handled = true;
                    TriggerAction(_actionItems[index]);
                }
            }
        }
    }
}
