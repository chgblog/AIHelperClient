// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Shapes;
using AIHelper.Models;
using AIHelper.Services;

namespace AIHelper.Views
{
    public partial class SelectionToolbarWindow : Window
    {
        private string _selectedText;
        private List<ActionItem> _actions;
        private DispatcherTimer _autoHideTimer;
        private Point _currentScreenPos;
        private bool _isExpanded;
        private int _autoHideSeconds = 3;
        private int _copyMode = 0;
        private const int MaxInitialActions = 5;

        public event Action<ActionItem, string> ActionRequested;

        public SelectionToolbarWindow()
        {
            InitializeComponent();

            _autoHideTimer = new DispatcherTimer();
            _autoHideTimer.Interval = TimeSpan.FromSeconds(_autoHideSeconds);
            _autoHideTimer.Tick += (s, e) => HideToolbar();
        }

        public void ShowAt(string text, Point screenPos, List<ActionItem> actions, int autoHideSeconds = 3, int copyMode = 0)
        {
            _autoHideSeconds = autoHideSeconds > 0 ? autoHideSeconds : 3;
            _selectedText = text;
            _actions = actions?.OrderBy(a => a.SortOrder).ToList();
            _currentScreenPos = screenPos;
            _isExpanded = false;
            _copyMode = copyMode;

            BuildButtons();
            PositionWindow(_currentScreenPos);

            Show();
            _autoHideTimer.Interval = TimeSpan.FromSeconds(_autoHideSeconds);
            StartAutoHideTimer();
            PlayShowAnimation();
        }

        public void HideToolbar()
        {
            StopAutoHideTimer();
            PlayHideAnimation(() => Hide());
        }

        private void Window_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            HideToolbar();
            e.Handled = true;
        }

        private void BuildButtons()
        {
            buttonPanel.Children.Clear();
            bool hasActions = _actions != null && _actions.Count > 0;
            if (!hasActions && _copyMode == 0) return;

            bool isFirst = true;

            Button CreateCopyButton()
            {
                var btn = new Button
                {
                    Content = "📋 复制",
                    Style = (Style)FindResource("ToolbarButtonStyle")
                };

                btn.Click += (s, e) =>
                {
                    try
                    {
                        ClipboardService.SetText(_selectedText);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError("SelectionToolbarWindow: Copy failed.", ex);
                    }
                    HideToolbar();
                };

                return btn;
            }

            // 1. 复制按钮在首位
            if (_copyMode == 1)
            {
                buttonPanel.Children.Add(CreateCopyButton());
                isFirst = false;
            }

            // 2. 快捷动作按钮
            if (hasActions)
            {
                bool hasMore = _actions.Count > MaxInitialActions && !_isExpanded;
                var displayActions = hasMore ? _actions.Take(MaxInitialActions) : _actions;

                foreach (var action in displayActions)
                {
                    if (!isFirst)
                    {
                        var sep = new Rectangle { Style = (Style)FindResource("SeparatorStyle") };
                        buttonPanel.Children.Add(sep);
                    }

                    var icon = GetActionIcon(action);
                    var btn = new Button
                    {
                        Content = (string.IsNullOrEmpty(icon) ? "" : icon + " ") + action.Name,
                        Tag = action,
                        Style = (Style)FindResource("ToolbarButtonStyle")
                    };

                    btn.Click += (s, e) =>
                    {
                        ActionRequested?.Invoke(action, _selectedText);
                        HideToolbar();
                    };

                    buttonPanel.Children.Add(btn);
                    isFirst = false;
                }

                if (hasMore)
                {
                    var sep = new Rectangle { Style = (Style)FindResource("SeparatorStyle") };
                    buttonPanel.Children.Add(sep);

                    var moreBtn = new Button
                    {
                        Content = "更多 ▾",
                        Style = (Style)FindResource("ToolbarButtonStyle")
                    };

                    moreBtn.Click += (s, e) =>
                    {
                        _isExpanded = true;
                        BuildButtons();
                        PositionWindow(_currentScreenPos);
                        _autoHideTimer.Interval = TimeSpan.FromSeconds(_autoHideSeconds);
                        StartAutoHideTimer();
                    };

                    buttonPanel.Children.Add(moreBtn);
                    isFirst = false;
                }
            }

            // 3. 复制按钮在末位
            if (_copyMode == 2)
            {
                if (!isFirst)
                {
                    var sep = new Rectangle { Style = (Style)FindResource("SeparatorStyle") };
                    buttonPanel.Children.Add(sep);
                }
                buttonPanel.Children.Add(CreateCopyButton());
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
            if (name.Contains("审查") || name.Contains("分析")) return "🔍";
            return "✦";
        }

        private void PositionWindow(Point screenPos)
        {
            UpdateLayout();

            double dpiScaleX = 1.0;
            double dpiScaleY = 1.0;

            var source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                dpiScaleX = source.CompositionTarget.TransformFromDevice.M11;
                dpiScaleY = source.CompositionTarget.TransformFromDevice.M22;
            }

            double x = (screenPos.X * dpiScaleX) - (ActualWidth / 2.0);
            double y = (screenPos.Y * dpiScaleY) - ActualHeight - 12;

            var screenBounds = SystemParameters.WorkArea;

            if (y < screenBounds.Top) y = screenPos.Y * dpiScaleY + 24;
            if (x + ActualWidth > screenBounds.Right) x = screenBounds.Right - ActualWidth - 10;
            if (x < screenBounds.Left) x = screenBounds.Left + 10;

            Left = x;
            Top = y;
        }

        private void PlayShowAnimation()
        {
            var sb = new Storyboard();

            var opacityAnim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(opacityAnim, this);
            Storyboard.SetTargetProperty(opacityAnim, new PropertyPath(Window.OpacityProperty));

            var scaleXAnim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(scaleXAnim, WindowScale);
            Storyboard.SetTargetProperty(scaleXAnim, new PropertyPath(ScaleTransform.ScaleXProperty));

            var scaleYAnim = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(scaleYAnim, WindowScale);
            Storyboard.SetTargetProperty(scaleYAnim, new PropertyPath(ScaleTransform.ScaleYProperty));

            sb.Children.Add(opacityAnim);
            sb.Children.Add(scaleXAnim);
            sb.Children.Add(scaleYAnim);

            sb.Begin();
        }

        private void PlayHideAnimation(Action onCompleted)
        {
            var opacityAnim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(100));
            opacityAnim.Completed += (s, e) => onCompleted?.Invoke();
            BeginAnimation(Window.OpacityProperty, opacityAnim);
        }

        private void StartAutoHideTimer()
        {
            _autoHideTimer.Stop();
            _autoHideTimer.Start();
        }

        private void StopAutoHideTimer()
        {
            _autoHideTimer.Stop();
        }

        private void Window_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            StopAutoHideTimer();
        }

        private void Window_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _autoHideTimer.Interval = TimeSpan.FromSeconds(_autoHideSeconds);
            StartAutoHideTimer();
        }
    }
}
