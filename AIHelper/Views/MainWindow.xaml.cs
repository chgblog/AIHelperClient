// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AIHelper.Models;
using AIHelper.Services;

namespace AIHelper.Views
{
    public partial class MainWindow : Window
    {
        private AppSettings _settings;
        private readonly List<ChatMessage> _conversation = new List<ChatMessage>();
        private readonly Dictionary<int, ActionItem> _hotkeyActionMap = new Dictionary<int, ActionItem>();
        private AiClientService _aiClient;
        private CancellationTokenSource _requestCts;
        private SelectionToolbarWindow _selectionToolbar;
        private SettingsWindow _settingsWindow;
        private int _panelHotkeyId = -1;
        private bool _loadingProviders;

        public bool IsExiting { get; set; }
        public bool IsClosed { get; private set; }

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += MainWindow_SourceInitialized;
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            try
            {
                _settings = SettingsService.Instance.Load();
                Width = _settings.WindowWidth;
                Height = _settings.WindowHeight;

                HotkeyService.Instance.Initialize(this);
                HotkeyService.Instance.HotkeyPressed += HotkeyService_HotkeyPressed;
                RegisterHotkeys();

                _selectionToolbar = new SelectionToolbarWindow();
                _selectionToolbar.ActionRequested += SelectionToolbar_ActionRequested;
                TextSelectionService.Instance.TextSelected += TextSelectionService_TextSelected;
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
            _panelHotkeyId = HotkeyService.Instance.RegisterHotkey(
                _settings.PanelHotkeyModifiers, _settings.PanelHotkeyKey);

            foreach (var action in _settings.Actions.OrderBy(a => a.SortOrder))
            {
                if (string.IsNullOrWhiteSpace(action.HotkeyKey)) continue;
                var id = HotkeyService.Instance.RegisterHotkey(action.HotkeyModifiers, action.HotkeyKey);
                if (id > 0) _hotkeyActionMap[id] = action;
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

            if (_hotkeyActionMap.TryGetValue(id, out var action))
            {
                var content = ClipboardService.GetText();
                var prompt = BuildActionPrompt(action, content);
                ShowAndActivate();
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
                if (_settings.Actions.Count == 0) return;
                _selectionToolbar.ShowAt(selectedText, screenPosition, _settings.Actions,
                    _settings.SelectionToolbarAutoHideSeconds);
            }));
        }

        private void SelectionToolbar_ActionRequested(ActionItem action, string selectedText)
        {
            ShowAndActivate();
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
            if (action != null) _ = SendPromptAsync(BuildActionPrompt(action, text));
        }

        private async Task SendPromptAsync(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt) || _requestCts != null) return;
            var provider = _settings.GetActiveProvider();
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
            AddMessageControl(userMessage.Role, userMessage.Content);

            var assistantBox = AddMessageControl("assistant", "");
            var assistantContent = new StringBuilder();
            var renderLock = new object();
            var renderQueued = false;

            Action renderAssistant = () =>
            {
                string snapshot;
                lock (renderLock)
                {
                    snapshot = assistantContent.ToString();
                    renderQueued = false;
                }
                assistantBox.Document = MarkdownRenderer.Render(snapshot);
                ScrollToEnd();
            };

            Action<string> onDelta = delta =>
            {
                if (string.IsNullOrEmpty(delta)) return;
                lock (renderLock)
                {
                    assistantContent.Append(delta);
                    if (renderQueued) return;
                    renderQueued = true;
                }

                // Coalesce fast token bursts. Parsing the whole Markdown document
                // for every token was the main source of UI stalls.
                _ = Task.Delay(45).ContinueWith(_ =>
                {
                    if (IsClosed) return;
                    Dispatcher.BeginInvoke(renderAssistant, DispatcherPriority.Background);
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            };

            _requestCts = new CancellationTokenSource();
            SetBusy(true);
            txtStatus.Text = $"正在请求 {provider.Name} / {provider.Model}";

            try
            {
                var response = await _aiClient.StreamCompletionAsync(
                    provider,
                    _conversation,
                    onDelta,
                    _requestCts.Token);

                if (string.IsNullOrWhiteSpace(response)) response = "未收到可显示的内容。";
                lock (renderLock)
                {
                    assistantContent.Clear();
                    assistantContent.Append(response);
                    renderQueued = false;
                }
                await Dispatcher.InvokeAsync(renderAssistant, DispatcherPriority.Send);
                _conversation.Add(new ChatMessage { Role = "assistant", Content = response });
                txtStatus.Text = "完成";
            }
            catch (OperationCanceledException)
            {
                _conversation.Remove(userMessage);
                lock (renderLock)
                {
                    if (assistantContent.Length == 0) assistantContent.Append("请求已取消。");
                    renderQueued = false;
                }
                await Dispatcher.InvokeAsync(renderAssistant, DispatcherPriority.Send);
                txtStatus.Text = "已取消";
            }
            catch (Exception ex)
            {
                _conversation.Remove(userMessage);
                assistantBox.Foreground = new SolidColorBrush(Color.FromRgb(255, 142, 132));
                lock (renderLock)
                {
                    assistantContent.Clear();
                    assistantContent.Append("请求失败：" + ex.Message);
                    renderQueued = false;
                }
                await Dispatcher.InvokeAsync(renderAssistant, DispatcherPriority.Send);
                txtStatus.Text = "请求失败";
                Logger.LogError("AI request failed", ex);
            }
            finally
            {
                _requestCts.Dispose();
                _requestCts = null;
                SetBusy(false);
                ScrollToEnd();
            }
        }

        private RichTextBox AddMessageControl(string role, string content)
        {
            var isUser = role == "user";
            var container = new StackPanel
            {
                HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
                MaxWidth = isUser ? 560 : double.PositiveInfinity,
                Margin = new Thickness(isUser ? 80 : 0, 0, isUser ? 0 : 40, 14)
            };
            container.Children.Add(new TextBlock
            {
                Text = isUser ? "你" : "AI",
                Foreground = new SolidColorBrush(Color.FromRgb(160, 160, 176)),
                FontSize = 11,
                Margin = new Thickness(4, 0, 0, 5)
            });

            var textBox = new RichTextBox
            {
                IsReadOnly = true,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Background = new SolidColorBrush(isUser
                    ? Color.FromRgb(56, 42, 84)
                    : Color.FromRgb(30, 30, 46)),
                BorderBrush = new SolidColorBrush(isUser
                    ? Color.FromRgb(124, 58, 237)
                    : Color.FromRgb(58, 58, 94)),
                Foreground = new SolidColorBrush(Color.FromRgb(224, 224, 224)),
                FontSize = 14,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Document = MarkdownRenderer.Render(content ?? "")
            };
            container.Children.Add(textBox);
            conversationPanel.Children.Add(container);
            ScrollToEnd();
            return textBox;
        }

        private void SetBusy(bool busy)
        {
            btnSend.IsEnabled = !busy;
            cmbProviders.IsEnabled = !busy;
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
            cmbProviders.ItemsSource = null;
            cmbProviders.ItemsSource = _settings.Providers;
            cmbProviders.SelectedItem = _settings.GetActiveProvider();
            _loadingProviders = false;
        }

        private void CmbProviders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loadingProviders || !(cmbProviders.SelectedItem is AiProvider provider)) return;
            foreach (var item in _settings.Providers) item.IsActive = item.Id == provider.Id;
            _settings.ActiveProviderId = provider.Id;
            SettingsService.Instance.Save(_settings);
            StartNewConversation();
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
            service.EnableClipboardEnhancement = _settings.EnableClipboardEnhancementToolbar;
            service.AppScopeMode = _settings.SelectionAppScopeMode;
            service.AppScopeApps = _settings.SelectionAppScopeApps ?? "";
            if (_settings.EnableSelectionToolbar) service.Install(); else service.Uninstall();
        }

        private void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var prompt = txtPrompt.Text;
            if (string.IsNullOrWhiteSpace(prompt) || _requestCts != null) return;
            if (!IsProviderReady(_settings.GetActiveProvider()))
            {
                ShowSettings(1);
                return;
            }
            txtPrompt.Clear();
            _ = SendPromptAsync(prompt);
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
            _requestCts?.Cancel();
            _conversation.Clear();
            conversationPanel.Children.Clear();
            conversationPanel.Children.Add(emptyState);
            emptyState.Visibility = Visibility.Visible;
            txtStatus.Text = "新会话";
            txtPrompt.Focus();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            }
            else if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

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

        public void ShowAndActivate()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void BtnClose_Click(object sender, RoutedEventArgs e) => Hide();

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
