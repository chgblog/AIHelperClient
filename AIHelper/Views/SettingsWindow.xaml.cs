using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AIHelper.Models;
using AIHelper.Services;

namespace AIHelper.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly AppSettings _settings;
        private string _panelModifiers;
        private string _panelKey;

        public SettingsWindow(int initialTabIndex = 0)
        {
            InitializeComponent();
            _settings = SettingsService.Instance.Load();
            LoadSettings();
            SelectTab(initialTabIndex);
        }

        public void SelectTab(int index)
        {
            if (index >= 0 && index < tabControl.Items.Count) tabControl.SelectedIndex = index;
        }

        private void LoadSettings()
        {
            chkShowOnStartup.IsChecked = _settings.ShowMainWindowOnStartup;
            chkAutoStart.IsChecked = _settings.AutoStart;
            txtProxy.Text = _settings.ProxyServer ?? "";
            _panelModifiers = _settings.PanelHotkeyModifiers ?? "";
            _panelKey = _settings.PanelHotkeyKey ?? "";
            txtPanelHotkey.Text = FormatHotkey(_panelModifiers, _panelKey);

            dgProviders.ItemsSource = _settings.Providers;
            dgActions.ItemsSource = _settings.Actions;

            chkSelectionToolbar.IsChecked = _settings.EnableSelectionToolbar;
            chkClipboardEnhancement.IsChecked = _settings.EnableClipboardEnhancementToolbar;
            cmbScope.SelectedIndex = Math.Max(0, Math.Min(2, _settings.SelectionAppScopeMode));
            txtScopeApps.Text = _settings.SelectionAppScopeApps ?? "";
            txtAutoHideSeconds.Text = _settings.SelectionToolbarAutoHideSeconds.ToString();
            UpdateSelectionControlState();
        }

        private void TxtPanelHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifier(key)) return;

            var modifiers = new List<string>();
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers.Add("Ctrl");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers.Add("Alt");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers.Add("Shift");
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers.Add("Win");
            _panelModifiers = string.Join("+", modifiers);
            _panelKey = key.ToString();
            txtPanelHotkey.Text = FormatHotkey(_panelModifiers, _panelKey);
        }

        private static bool IsModifier(Key key)
        {
            return key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt
                || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin;
        }

        private static string FormatHotkey(string modifiers, string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "未设置";
            return string.IsNullOrWhiteSpace(modifiers) ? key : modifiers.Replace("+", " + ") + " + " + key;
        }

        private void ProviderActive_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is RadioButton radio) || !(radio.DataContext is AiProvider selected)) return;
            foreach (var provider in _settings.Providers) provider.IsActive = provider.Id == selected.Id;
            _settings.ActiveProviderId = selected.Id;
            dgProviders.Items.Refresh();
        }

        private void BtnAddProvider_Click(object sender, RoutedEventArgs e)
        {
            var provider = new AiProvider
            {
                Name = "新提供商",
                Protocol = AiProviderProtocols.OpenAi,
                BaseUrl = AiProviderProtocols.GetDefaultBaseUrl(AiProviderProtocols.OpenAi),
                Model = "gpt-4o-mini",
                IsActive = _settings.Providers.Count == 0
            };
            var dialog = new ProviderEditWindow(provider, txtProxy.Text) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            _settings.Providers.Add(provider);
            if (provider.IsActive) SetActiveProvider(provider);
            dgProviders.Items.Refresh();
            dgProviders.SelectedItem = provider;
        }

        private void BtnEditProvider_Click(object sender, RoutedEventArgs e)
        {
            if (!(dgProviders.SelectedItem is AiProvider provider))
            {
                MessageBox.Show("请先选择要编辑的提供商。", "提供商", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new ProviderEditWindow(provider, txtProxy.Text) { Owner = this };
            if (dialog.ShowDialog() == true) dgProviders.Items.Refresh();
        }

        private void BtnDeleteProvider_Click(object sender, RoutedEventArgs e)
        {
            if (!(dgProviders.SelectedItem is AiProvider provider)) return;
            if (_settings.Providers.Count == 1)
            {
                MessageBox.Show("至少保留一个提供商。", "提供商", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _settings.Providers.Remove(provider);
            if (provider.IsActive) SetActiveProvider(_settings.Providers[0]);
            dgProviders.Items.Refresh();
        }

        private void SetActiveProvider(AiProvider selected)
        {
            foreach (var provider in _settings.Providers) provider.IsActive = provider.Id == selected.Id;
            _settings.ActiveProviderId = selected.Id;
        }

        private void BtnAddAction_Click(object sender, RoutedEventArgs e)
        {
            var action = new ActionItem
            {
                Name = "新动作",
                Prompt = "{content}",
                SortOrder = _settings.Actions.Count + 1,
                Icon = "AI"
            };
            var dialog = new ActionEditWindow(action, "添加动作") { Owner = this };
            if (dialog.ShowDialog() != true) return;
            _settings.Actions.Add(action);
            NormalizeActions();
            RefreshActions(action);
        }

        private void BtnEditAction_Click(object sender, RoutedEventArgs e)
        {
            if (!(dgActions.SelectedItem is ActionItem action))
            {
                MessageBox.Show("请先选择要编辑的动作。", "快捷动作", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var clone = CloneAction(action);
            var dialog = new ActionEditWindow(clone, "编辑动作") { Owner = this };
            if (dialog.ShowDialog() != true) return;
            action.Name = clone.Name;
            action.Icon = clone.Icon;
            action.Prompt = clone.Prompt;
            action.HotkeyModifiers = clone.HotkeyModifiers;
            action.HotkeyKey = clone.HotkeyKey;
            action.SortOrder = clone.SortOrder;
            NormalizeActions();
            RefreshActions(action);
        }

        private static ActionItem CloneAction(ActionItem action)
        {
            return new ActionItem
            {
                Id = action.Id,
                Name = action.Name,
                Icon = action.Icon,
                Prompt = action.Prompt,
                HotkeyModifiers = action.HotkeyModifiers,
                HotkeyKey = action.HotkeyKey,
                IsBuiltIn = action.IsBuiltIn,
                SortOrder = action.SortOrder
            };
        }

        private void BtnDeleteAction_Click(object sender, RoutedEventArgs e)
        {
            if (!(dgActions.SelectedItem is ActionItem action)) return;
            _settings.Actions.Remove(action);
            NormalizeActions();
            RefreshActions(null);
        }

        private void BtnMoveUp_Click(object sender, RoutedEventArgs e) => MoveAction(-1);
        private void BtnMoveDown_Click(object sender, RoutedEventArgs e) => MoveAction(1);

        private void MoveAction(int delta)
        {
            if (!(dgActions.SelectedItem is ActionItem action)) return;
            var index = _settings.Actions.IndexOf(action);
            var target = index + delta;
            if (target < 0 || target >= _settings.Actions.Count) return;
            _settings.Actions.RemoveAt(index);
            _settings.Actions.Insert(target, action);
            for (var i = 0; i < _settings.Actions.Count; i++) _settings.Actions[i].SortOrder = i + 1;
            RefreshActions(action);
        }

        private void NormalizeActions()
        {
            _settings.Actions = _settings.Actions.OrderBy(a => a.SortOrder).ToList();
            for (var i = 0; i < _settings.Actions.Count; i++) _settings.Actions[i].SortOrder = i + 1;
        }

        private void RefreshActions(ActionItem selected)
        {
            dgActions.ItemsSource = null;
            dgActions.ItemsSource = _settings.Actions;
            dgActions.SelectedItem = selected;
        }

        private void SelectionSettingChanged(object sender, RoutedEventArgs e) => UpdateSelectionControlState();
        private void Scope_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionControlState();

        private void UpdateSelectionControlState()
        {
            if (chkSelectionToolbar == null || cmbScope == null) return;
            var enabled = chkSelectionToolbar.IsChecked == true;
            chkClipboardEnhancement.IsEnabled = enabled;
            cmbScope.IsEnabled = enabled;
            txtScopeApps.IsEnabled = enabled && cmbScope.SelectedIndex != 0;
            txtAutoHideSeconds.IsEnabled = enabled;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.Providers.Count == 0)
            {
                MessageBox.Show("至少需要配置一个提供商。", "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(_panelKey))
            {
                MessageBox.Show("动作面板快捷键不能为空。", "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _settings.ShowMainWindowOnStartup = chkShowOnStartup.IsChecked == true;
            _settings.AutoStart = chkAutoStart.IsChecked == true;
            _settings.ProxyServer = txtProxy.Text?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(_settings.ProxyServer) &&
                (!Uri.TryCreate(_settings.ProxyServer, UriKind.Absolute, out var proxyUri) ||
                 (proxyUri.Scheme != Uri.UriSchemeHttp && proxyUri.Scheme != Uri.UriSchemeHttps) ||
                 !string.IsNullOrEmpty(proxyUri.UserInfo)))
            {
                MessageBox.Show("代理地址必须是有效的 HTTP/HTTPS 地址，且不能包含用户名或密码。", "设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _settings.PanelHotkeyModifiers = _panelModifiers;
            _settings.PanelHotkeyKey = _panelKey;
            _settings.EnableSelectionToolbar = chkSelectionToolbar.IsChecked == true;
            _settings.EnableClipboardEnhancementToolbar = chkClipboardEnhancement.IsChecked == true;
            _settings.SelectionAppScopeMode = Math.Max(0, cmbScope.SelectedIndex);
            _settings.SelectionAppScopeApps = txtScopeApps.Text?.Trim() ?? "";
            _settings.SelectionToolbarAutoHideSeconds = int.TryParse(txtAutoHideSeconds.Text, out var seconds) && seconds > 0
                ? seconds : 4;

            var active = _settings.GetActiveProvider() ?? _settings.Providers[0];
            SetActiveProvider(active);
            NormalizeActions();
            SettingsService.Instance.Save(_settings);
            AutoStartService.SetAutoStart(_settings.AutoStart);
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
