// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using AIHelper.Models;
using AIHelper.Services;

namespace AIHelper.Views
{
    public partial class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        private const uint GA_ROOT = 2;

        private AppSettings _settings;
        private readonly List<ChatMessage> _conversation = new List<ChatMessage>();
        private readonly Dictionary<int, ActionItem> _hotkeyActionMap = new Dictionary<int, ActionItem>();
        private AiClientService _aiClient;
        private CancellationTokenSource _requestCts;
        private SelectionToolbarWindow _selectionToolbar;
        private SettingsWindow _settingsWindow;
        private int _panelHotkeyId = -1;
        private int _mainWindowHotkeyId = -1;
        private bool _loadingProviders;
        private bool _loadingModels;

        public bool IsExiting { get; set; }
        public bool IsClosed { get; private set; }

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += MainWindow_SourceInitialized;
            KeyDown += MainWindow_KeyDown;
        }

        private void MainWindow_KeyDown(object sender, KeyEventArgs e)
        {
            // Global in-window shortcut Ctrl+N for new chat
            if (e.Key == Key.N && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                e.Handled = true;
                StartNewConversation();
            }
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            try
            {
                _settings = SettingsService.Instance.Load();
                Width = Math.Max(640, _settings.WindowWidth);
                Height = Math.Max(600, _settings.WindowHeight);

                HotkeyService.Instance.Initialize(this);
                HotkeyService.Instance.HotkeyPressed += HotkeyService_HotkeyPressed;
                RegisterHotkeys();

                _selectionToolbar = new SelectionToolbarWindow();
                _selectionToolbar.ActionRequested += SelectionToolbar_ActionRequested;
                TextSelectionService.Instance.TextSelected += TextSelectionService_TextSelected;
                TextSelectionService.Instance.DismissRequested += TextSelectionService_DismissRequested;
                ApplySelectionSettings();

                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                source?.AddHook(WndProc);
                RecreateAiClient();
                LoadProviders();

                if (_settings.IsFirstRun)
                {
                    _settings.IsFirstRun = false;
                    SettingsService.Instance.Save(_settings);
                    Dispatcher.BeginInvoke(new Action(() => ShowSettings(1)));
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Main window initialization failed", ex);
                MessageBox.Show(ex.Message, "AIHelper", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == App.WM_SHOWFIRSTINSTANCE)
            {
                ShowAndActivate();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void RegisterHotkeys()
        {
            HotkeyService.Instance.UnregisterAll();
            _hotkeyActionMap.Clear();
            _panelHotkeyId = -1;
            _mainWindowHotkeyId = -1;

            if (!string.IsNullOrEmpty(_settings?.PanelHotkeyKey))
            {
                _panelHotkeyId = HotkeyService.Instance.RegisterHotkey(
                    _settings.PanelHotkeyModifiers, _settings.PanelHotkeyKey);
            }

            if (!string.IsNullOrEmpty(_settings?.MainWindowHotkeyKey))
            {
                _mainWindowHotkeyId = HotkeyService.Instance.RegisterHotkey(
                    _settings.MainWindowHotkeyModifiers, _settings.MainWindowHotkeyKey);
            }

            if (_settings?.Actions != null)
            {
                foreach (var action in _settings.Actions.OrderBy(a => a.SortOrder))
                {
                    if (string.IsNullOrWhiteSpace(action.HotkeyKey)) continue;
                    var id = HotkeyService.Instance.RegisterHotkey(action.HotkeyModifiers, action.HotkeyKey);
                    if (id > 0) _hotkeyActionMap[id] = action;
                }
            }
        }

        private void HotkeyService_HotkeyPressed(int id)
        {
            if (id == _panelHotkeyId)
            {
                ShowAndActivate();
                ToggleActionPanel();
                return;
            }

            if (id == _mainWindowHotkeyId)
            {
                ToggleMainWindow();
                return;
            }

            if (_hotkeyActionMap.TryGetValue(id, out var action))
            {
                var content = ClipboardService.GetText();
                var prompt = BuildActionPrompt(action, content);
                ShowAndActivate();
                StartNewConversation();
                _ = SendPromptAsync(prompt);
            }
        }

        private void ToggleActionPanel()
        {
            if (actionPanel.Visibility == Visibility.Visible)
            {
                actionPanel.Visibility = Visibility.Collapsed;
                return;
            }
            actionPanel.LoadActions(_settings.Actions);
            actionPanel.SetContent(ClipboardService.GetText());
            actionPanel.Visibility = Visibility.Visible;
        }

        private void TextSelectionService_TextSelected(string selectedText, Point screenPosition)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                int copyMode = _settings?.SelectionToolbarCopyMode ?? 0;
                bool hasActions = _settings?.Actions != null && _settings.Actions.Count > 0;
                if (hasActions || copyMode > 0)
                {
                    int autoHideSeconds = _settings.SelectionToolbarAutoHideSeconds > 0 ? _settings.SelectionToolbarAutoHideSeconds : 3;
                    _selectionToolbar?.ShowAt(selectedText, screenPosition, _settings.Actions,
                        autoHideSeconds, copyMode);
                }
            }));
        }

        private void TextSelectionService_DismissRequested()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (_selectionToolbar != null && _selectionToolbar.IsVisible)
                    {
                        _selectionToolbar.HideToolbar();
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("Error in TextSelectionService_DismissRequested", ex);
                }
            }));
        }

        private void SelectionToolbar_ActionRequested(ActionItem action, string selectedText)
        {
            ShowAndActivate();
            StartNewConversation();
            _ = SendPromptAsync(BuildActionPrompt(action, selectedText));
        }

        private static string BuildActionPrompt(ActionItem action, string content)
        {
            var template = action?.Prompt ?? "{content}";
            return template.Replace("{content}", content ?? "");
        }

        private void ActionPanel_ActionSubmitted(ActionItem action, string text)
        {
            actionPanel.Visibility = Visibility.Collapsed;
            if (action != null)
            {
                StartNewConversation();
                _ = SendPromptAsync(BuildActionPrompt(action, text));
            }
        }

        private async Task SendPromptAsync(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _requestCts != null) return;
            var provider = _settings.GetActiveProvider();
            if (cmbModels.SelectedItem is AiModel selectedModel && provider != null && !string.IsNullOrWhiteSpace(selectedModel.Id))
            {
                provider.Model = selectedModel.Id;
            }

            if (!IsProviderReady(provider))
            {
                txtStatus.Text = "请先完成提供商配置";
                ShowSettings(1);
                return;
            }

            emptyState.Visibility = Visibility.Collapsed;
            actionPanel.Visibility = Visibility.Collapsed;

            var userMessage = new ChatMessage { Role = "user", Content = prompt.Trim() };
            _conversation.Add(userMessage);
            AddUserMessageBubble(userMessage.Content);

            var (aiCard, contentContainer, modelBadge, streamingIndicator) = AddAiMessageBubble(provider.Name + " / " + provider.Model);

            var cts = new CancellationTokenSource();
            _requestCts = cts;
            SetBusy(true);
            txtStatus.Text = $"正在请求 {provider.Name} ({provider.Model})...";

            var sb = new StringBuilder();
            var lastRenderTime = DateTime.UtcNow;

            try
            {
                var completionResult = await _aiClient.StreamCompletionAsync(
                    provider,
                    _conversation,
                    delta => Dispatcher.Invoke(() =>
                    {
                        if (cts.IsCancellationRequested || _requestCts != cts) return;
                        sb.Append(delta);
                        // Throttle full markdown re-renders slightly for high-frequency streaming
                        if ((DateTime.UtcNow - lastRenderTime).TotalMilliseconds > 60)
                        {
                            lastRenderTime = DateTime.UtcNow;
                            contentContainer.Children.Clear();
                            contentContainer.Children.Add(MarkdownRendererService.RenderMarkdown(sb.ToString(), false));
                            ScrollToEnd();
                        }
                    }),
                    cts.Token);

                if (cts.IsCancellationRequested || _requestCts != cts) return;

                var response = completionResult?.Content;
                if (string.IsNullOrWhiteSpace(response)) response = sb.ToString();
                if (string.IsNullOrWhiteSpace(response)) response = "未收到可显示的内容。";

                // Final clean render
                contentContainer.Children.Clear();
                contentContainer.Children.Add(MarkdownRendererService.RenderMarkdown(response, false));
                streamingIndicator.Visibility = Visibility.Collapsed;

                var assistantMessage = new ChatMessage { Role = "assistant", Content = response };
                _conversation.Add(assistantMessage);
                txtStatus.Text = completionResult?.FormatPerformanceStats() ?? "完成";
            }
            catch (OperationCanceledException)
            {
                if (_requestCts != cts) return;
                streamingIndicator.Visibility = Visibility.Collapsed;
                if (sb.Length > 0)
                {
                    contentContainer.Children.Clear();
                    contentContainer.Children.Add(MarkdownRendererService.RenderMarkdown(sb.ToString(), false));
                    _conversation.Add(new ChatMessage { Role = "assistant", Content = sb.ToString() });
                }
                else
                {
                    _conversation.Remove(userMessage);
                    contentContainer.Children.Clear();
                    contentContainer.Children.Add(new TextBlock
                    {
                        Text = "请求已取消。",
                        Foreground = (Brush)FindResource("MutedForeground"),
                        FontStyle = FontStyles.Italic
                    });
                }
                txtStatus.Text = "已取消";
            }
            catch (Exception ex)
            {
                if (_requestCts != cts) return;
                streamingIndicator.Visibility = Visibility.Collapsed;
                _conversation.Remove(userMessage);
                contentContainer.Children.Clear();
                contentContainer.Children.Add(new TextBlock
                {
                    Text = "❌ 请求失败：" + ex.Message,
                    Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
                    FontSize = 13.5,
                    TextWrapping = TextWrapping.Wrap
                });
                txtStatus.Text = "请求失败";
                Logger.LogError("AI request failed", ex);
            }
            finally
            {
                if (_requestCts == cts)
                {
                    _requestCts = null;
                    cts.Dispose();
                    SetBusy(false);
                    ScrollToEnd();
                }
            }
        }

        private void AddUserMessageBubble(string content)
        {
            var row = new Grid
            {
                Margin = new Thickness(60, 0, 0, 16),
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var bubble = new Border
            {
                Background = (Brush)FindResource("UserBubbleBrush"),
                BorderBrush = (Brush)FindResource("UserBubbleBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14, 14, 2, 14),
                Padding = new Thickness(14, 10, 14, 10),
                MaxWidth = 620,
                SnapsToDevicePixels = true
            };

            var stack = new StackPanel();

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var roleLabel = new TextBlock
            {
                Text = "你",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("AppAccent")
            };
            DockPanel.SetDock(roleLabel, Dock.Left);
            header.Children.Add(roleLabel);

            var copyBtn = new Button
            {
                Content = "复制",
                FontSize = 11,
                Padding = new Thickness(6, 1, 6, 1),
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("MutedForeground"),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            copyBtn.Click += (s, e) =>
            {
                ClipboardService.SetText(content);
                copyBtn.Content = "✓ 已复制";
            };
            DockPanel.SetDock(copyBtn, Dock.Right);
            header.Children.Add(copyBtn);

            stack.Children.Add(header);
            stack.Children.Add(MarkdownRendererService.RenderMarkdown(content, isUser: true));
            bubble.Child = stack;

            bubble.MouseEnter += (s, e) => copyBtn.Visibility = Visibility.Visible;
            bubble.MouseLeave += (s, e) => copyBtn.Visibility = Visibility.Collapsed;

            row.Children.Add(bubble);
            conversationPanel.Children.Add(row);
            ScrollToEnd();
        }

        private (Border Card, StackPanel ContentContainer, TextBlock ModelBadge, Ellipse StreamingDot) AddAiMessageBubble(string providerModel)
        {
            var row = new Grid
            {
                Margin = new Thickness(0, 0, 60, 16),
                HorizontalAlignment = HorizontalAlignment.Left
            };

            var bubble = new Border
            {
                Background = (Brush)FindResource("AiBubbleBrush"),
                BorderBrush = (Brush)FindResource("AiBubbleBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14, 14, 14, 2),
                Padding = new Thickness(16, 12, 16, 12),
                MaxWidth = 720,
                SnapsToDevicePixels = true
            };

            var stack = new StackPanel();

            // Header Bar
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            var leftBadge = new StackPanel { Orientation = Orientation.Horizontal };
            var streamingDot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = (Brush)FindResource("AppAccent"),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftBadge.Children.Add(streamingDot);

            var modelBadge = new TextBlock
            {
                Text = providerModel,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("MutedForeground"),
                VerticalAlignment = VerticalAlignment.Center
            };
            leftBadge.Children.Add(modelBadge);

            DockPanel.SetDock(leftBadge, Dock.Left);
            header.Children.Add(leftBadge);

            // Action Toolbar (Copy, Regenerate, Delete)
            var actionToolbar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Visibility = Visibility.Collapsed
            };

            var copyBtn = new Button
            {
                Content = "复制",
                FontSize = 11,
                Padding = new Thickness(6, 1, 6, 1),
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("MutedForeground"),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand
            };

            var regenBtn = new Button
            {
                Content = "重新生成",
                FontSize = 11,
                Padding = new Thickness(6, 1, 6, 1),
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("MutedForeground"),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand
            };

            var deleteBtn = new Button
            {
                Content = "删除",
                FontSize = 11,
                Padding = new Thickness(6, 1, 6, 1),
                Background = Brushes.Transparent,
                Foreground = (Brush)FindResource("MutedForeground"),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };

            actionToolbar.Children.Add(copyBtn);
            actionToolbar.Children.Add(regenBtn);
            actionToolbar.Children.Add(deleteBtn);

            DockPanel.SetDock(actionToolbar, Dock.Right);
            header.Children.Add(actionToolbar);

            stack.Children.Add(header);

            // Content container
            var contentContainer = new StackPanel { Orientation = Orientation.Vertical };
            stack.Children.Add(contentContainer);

            bubble.Child = stack;

            bubble.MouseEnter += (s, e) => actionToolbar.Visibility = Visibility.Visible;
            bubble.MouseLeave += (s, e) => actionToolbar.Visibility = Visibility.Collapsed;

            // Wire actions
            copyBtn.Click += (s, e) =>
            {
                var lastMsg = _conversation.LastOrDefault(m => m.Role == "assistant");
                if (lastMsg != null)
                {
                    ClipboardService.SetText(lastMsg.Content);
                    copyBtn.Content = "✓ 已复制";
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    timer.Tick += (ts, te) => { copyBtn.Content = "复制"; timer.Stop(); };
                    timer.Start();
                }
            };

            regenBtn.Click += (s, e) =>
            {
                if (_requestCts != null) return;
                var lastUserMsg = _conversation.LastOrDefault(m => m.Role == "user");
                if (lastUserMsg != null)
                {
                    // Remove last assistant turn if exists
                    if (_conversation.Count > 0 && _conversation.Last().Role == "assistant")
                    {
                        _conversation.RemoveAt(_conversation.Count - 1);
                        conversationPanel.Children.Remove(row);
                    }
                    _conversation.Remove(lastUserMsg);
                    _ = SendPromptAsync(lastUserMsg.Content);
                }
            };

            deleteBtn.Click += (s, e) =>
            {
                conversationPanel.Children.Remove(row);
                if (_conversation.Count > 0 && _conversation.Last().Role == "assistant")
                {
                    _conversation.RemoveAt(_conversation.Count - 1);
                }
            };

            row.Children.Add(bubble);
            conversationPanel.Children.Add(row);
            ScrollToEnd();

            return (bubble, contentContainer, modelBadge, streamingDot);
        }

        private void SetBusy(bool busy)
        {
            btnSend.IsEnabled = !busy;
            cmbProviders.IsEnabled = !busy;
            cmbModels.IsEnabled = !busy;
            btnCancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ScrollToEnd()
        {
            Dispatcher.BeginInvoke(new Action(() => conversationScroll.ScrollToEnd()));
        }

        private static bool IsProviderReady(AiProvider provider)
        {
            return provider != null && !string.IsNullOrWhiteSpace(provider.BaseUrl)
                && !string.IsNullOrWhiteSpace(provider.Model);
        }

        private void LoadProviders()
        {
            _loadingProviders = true;
            try
            {
                cmbProviders.ItemsSource = null;
                cmbProviders.ItemsSource = _settings.Providers;
                var active = _settings.GetActiveProvider();
                cmbProviders.SelectedItem = active;
                LoadModelsForProvider(active);
            }
            finally
            {
                _loadingProviders = false;
            }
        }

        private void LoadModelsForProvider(AiProvider provider)
        {
            _loadingModels = true;
            try
            {
                var models = new List<AiModel>();
                if (provider != null)
                {
                    if (provider.Models != null && provider.Models.Count > 0)
                    {
                        models.AddRange(provider.Models);
                    }
                    if (!string.IsNullOrWhiteSpace(provider.Model) &&
                        !models.Any(m => string.Equals(m.Id, provider.Model, StringComparison.OrdinalIgnoreCase)))
                    {
                        models.Insert(0, new AiModel
                        {
                            Id = provider.Model,
                            Name = provider.Model,
                            Protocol = provider.Protocol
                        });
                    }
                }

                cmbModels.ItemsSource = null;
                cmbModels.ItemsSource = models;

                if (provider != null && !string.IsNullOrWhiteSpace(provider.Model))
                {
                    var selected = models.FirstOrDefault(m => string.Equals(m.Id, provider.Model, StringComparison.OrdinalIgnoreCase));
                    cmbModels.SelectedItem = selected ?? models.FirstOrDefault();
                }
                else
                {
                    cmbModels.SelectedItem = models.FirstOrDefault();
                }
            }
            finally
            {
                _loadingModels = false;
            }
        }

        private void CmbProviders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingProviders || !(cmbProviders.SelectedItem is AiProvider provider)) return;
            foreach (var item in _settings.Providers) item.IsActive = item.Id == provider.Id;
            _settings.ActiveProviderId = provider.Id;
            SettingsService.Instance.Save(_settings);
            LoadModelsForProvider(provider);
            StartNewConversation();
        }

        private void CmbModels_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingModels || !(cmbModels.SelectedItem is AiModel model)) return;
            var provider = _settings.GetActiveProvider();
            if (provider != null && !string.IsNullOrWhiteSpace(model.Id))
            {
                provider.Model = model.Id;
                SettingsService.Instance.Save(_settings);
            }
        }

        private void RecreateAiClient()
        {
            _aiClient?.Dispose();
            _aiClient = new AiClientService(_settings.ProxyServer);
        }

        private void ApplySelectionSettings()
        {
            var service = TextSelectionService.Instance;
            service.IsEnabled = _settings.EnableSelectionToolbar;
            service.AppScopeMode = _settings.SelectionAppScopeMode;
            service.AppScopeApps = _settings.SelectionAppScopeApps ?? "";
            if (_settings.EnableSelectionToolbar) service.Install(); else service.Uninstall();
        }

        private void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var prompt = txtPrompt.Text;
            txtPrompt.Clear();
            _ = SendPromptAsync(prompt);
        }

        private void BtnClearPrompt_Click(object sender, RoutedEventArgs e)
        {
            txtPrompt.Clear();
            txtPrompt.Focus();
        }

        private void SuggestionCard_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement elem && elem.Tag is string promptText)
            {
                txtPrompt.Text = promptText;
                txtPrompt.Focus();
                txtPrompt.CaretIndex = txtPrompt.Text.Length;
            }
        }

        private void TxtPrompt_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                e.Handled = true;
                BtnSend_Click(sender, e);
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => _requestCts?.Cancel();
        private void BtnNewChat_Click(object sender, RoutedEventArgs e) => StartNewConversation();

        private void StartNewConversation()
        {
            if (_requestCts != null)
            {
                var oldCts = _requestCts;
                _requestCts = null;
                try { oldCts.Cancel(); } catch { }
                try { oldCts.Dispose(); } catch { }
            }
            _conversation.Clear();
            conversationPanel.Children.Clear();
            conversationPanel.Children.Add(emptyState);
            emptyState.Visibility = Visibility.Visible;
            SetBusy(false);
            txtStatus.Text = "就绪";
            txtPrompt.Focus();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
            }
            else if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void BtnMaximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

        private void BtnSettings_Click(object sender, RoutedEventArgs e) => ShowSettings();

        public void ShowSettings(int initialTabIndex = 0)
        {
            if (_settingsWindow != null && _settingsWindow.IsLoaded)
            {
                _settingsWindow.SelectTab(initialTabIndex);
                _settingsWindow.Activate();
                return;
            }

            ShowAndActivate();
            _settingsWindow = new SettingsWindow(initialTabIndex) { Owner = this };
            if (_settingsWindow.ShowDialog() == true)
            {
                RefreshSettings();
                LoadProviders();
                RegisterHotkeys();
                RecreateAiClient();
            }
            _settingsWindow = null;
        }

        public void RefreshSettings()
        {
            _settings = SettingsService.Instance.Load();
            ApplySelectionSettings();
            ((App)Application.Current)?.UpdateTrayMenu();
        }

        /// <summary>
        /// 循环切换主界面显示与隐藏：未处于前台激活状态时打开并激活，已处于前台激活状态时关闭（隐藏到托盘）
        /// </summary>
        public void ToggleMainWindow()
        {
            if (IsMainWindowActive())
            {
                if (_settingsWindow != null && _settingsWindow.IsLoaded)
                {
                    _settingsWindow.Close();
                }
                if (actionPanel != null && actionPanel.Visibility == Visibility.Visible)
                {
                    actionPanel.Visibility = Visibility.Collapsed;
                }
                this.Hide();
            }
            else
            {
                ShowAndActivate();
            }
        }

        private bool IsMainWindowActive()
        {
            if (!this.IsVisible || this.WindowState == WindowState.Minimized)
            {
                return false;
            }

            var helper = new WindowInteropHelper(this);
            IntPtr mainHwnd = helper.Handle;
            if (mainHwnd == IntPtr.Zero)
            {
                return false;
            }

            IntPtr foregroundHwnd = GetForegroundWindow();
            if (foregroundHwnd == mainHwnd)
            {
                return true;
            }

            if (foregroundHwnd != IntPtr.Zero)
            {
                IntPtr rootHwnd = GetAncestor(foregroundHwnd, GA_ROOT);
                if (rootHwnd == mainHwnd)
                {
                    return true;
                }
            }

            if (_settingsWindow != null && _settingsWindow.IsLoaded)
            {
                var settingsHelper = new WindowInteropHelper(_settingsWindow);
                if (settingsHelper.Handle != IntPtr.Zero && (foregroundHwnd == settingsHelper.Handle || GetAncestor(foregroundHwnd, GA_ROOT) == settingsHelper.Handle))
                {
                    return true;
                }
            }

            return this.IsActive;
        }

        public void ShowAndActivate()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            _settings.WindowWidth = ActualWidth;
            _settings.WindowHeight = ActualHeight;
            SettingsService.Instance.Save(_settings);
            if (!IsExiting)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            IsClosed = true;
            _requestCts?.Cancel();
            _aiClient?.Dispose();
            base.OnClosed(e);
        }
    }
}
