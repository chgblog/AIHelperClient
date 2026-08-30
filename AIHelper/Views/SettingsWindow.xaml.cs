using System;
using System.Collections.Generic;
using System.IO;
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
        private AppSettings _settings;
        private string _panelModifiers;
        private string _panelKey;
        private string _mainWindowModifiers;
        private string _mainWindowKey;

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
            
            _panelModifiers = _settings.PanelHotkeyModifiers ?? "Ctrl+Alt";
            _panelKey = _settings.PanelHotkeyKey ?? "Space";
            txtPanelHotkey.Text = HotkeyService.FormatHotkey(_panelModifiers, _panelKey);

            _mainWindowModifiers = _settings.MainWindowHotkeyModifiers ?? "Shift";
            _mainWindowKey = _settings.MainWindowHotkeyKey ?? "Space";
            txtMainWindowHotkey.Text = HotkeyService.FormatHotkey(_mainWindowModifiers, _mainWindowKey);

            ValidatePanelHotkeyConflict();
            ValidateMainWindowHotkeyConflict();

            dgProviders.ItemsSource = _settings.Providers;
            dgActions.ItemsSource = _settings.Actions;

            chkEnableSelectionToolbar.IsChecked = _settings.EnableSelectionToolbar;
            int copyMode = _settings.SelectionToolbarCopyMode;
            if (copyMode == 1) cbiCopyFirst.IsSelected = true;
            else if (copyMode == 2) cbiCopyLast.IsSelected = true;
            else cbiCopyDisabled.IsSelected = true;

            int mode = _settings.SelectionAppScopeMode;
            if (mode == 1) rbScopeInclude.IsChecked = true;
            else if (mode == 2) rbScopeExclude.IsChecked = true;
            else rbScopeAll.IsChecked = true;

            txtSelectionAppScopeApps.Text = _settings.SelectionAppScopeApps ?? "";
            txtSelectionToolbarAutoHideSeconds.Text = (_settings.SelectionToolbarAutoHideSeconds > 0 ? _settings.SelectionToolbarAutoHideSeconds : 3).ToString();
            UpdateSelectionToolbarControlStates();
            UpdateAutoHideTip();
        }

        private void TxtPanelHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifier(key)) return;

            _panelModifiers = GetModifiersString();
            _panelKey = key.ToString();
            _settings.PanelHotkeyModifiers = _panelModifiers;
            _settings.PanelHotkeyKey = _panelKey;
            txtPanelHotkey.Text = HotkeyService.FormatHotkey(_panelModifiers, _panelKey);
            ValidatePanelHotkeyConflict();
            ValidateMainWindowHotkeyConflict();
        }

        private void TxtMainWindowHotkey_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (IsModifier(key)) return;

            _mainWindowModifiers = GetModifiersString();
            _mainWindowKey = key.ToString();
            _settings.MainWindowHotkeyModifiers = _mainWindowModifiers;
            _settings.MainWindowHotkeyKey = _mainWindowKey;
            txtMainWindowHotkey.Text = HotkeyService.FormatHotkey(_mainWindowModifiers, _mainWindowKey);
            ValidateMainWindowHotkeyConflict();
            ValidatePanelHotkeyConflict();
        }

        private void ValidatePanelHotkeyConflict()
        {
            if (tbPanelHotkeyConflict == null) return;

            if (string.IsNullOrWhiteSpace(_panelKey))
            {
                tbPanelHotkeyConflict.Text = "";
                tbPanelHotkeyConflict.Visibility = Visibility.Collapsed;
                return;
            }

            var conflict = HotkeyService.CheckInternalConflict(_panelModifiers, _panelKey, "Panel", null, _settings);
            if (conflict.HasConflict)
            {
                tbPanelHotkeyConflict.Text = conflict.ErrorMessage;
                tbPanelHotkeyConflict.Visibility = Visibility.Visible;
                return;
            }

            if (!HotkeyService.Instance.TestGlobalHotkeyAvailability(_panelModifiers, _panelKey, out string globalErr))
            {
                tbPanelHotkeyConflict.Text = globalErr ?? "该快捷键已被系统或其他程序占用";
                tbPanelHotkeyConflict.Visibility = Visibility.Visible;
                return;
            }

            tbPanelHotkeyConflict.Text = "";
            tbPanelHotkeyConflict.Visibility = Visibility.Collapsed;
        }

        private void ValidateMainWindowHotkeyConflict()
        {
            if (tbMainWindowHotkeyConflict == null) return;

            if (string.IsNullOrWhiteSpace(_mainWindowKey))
            {
                tbMainWindowHotkeyConflict.Text = "";
                tbMainWindowHotkeyConflict.Visibility = Visibility.Collapsed;
                return;
            }

            var conflict = HotkeyService.CheckInternalConflict(_mainWindowModifiers, _mainWindowKey, "MainWindow", null, _settings);
            if (conflict.HasConflict)
            {
                tbMainWindowHotkeyConflict.Text = conflict.ErrorMessage;
                tbMainWindowHotkeyConflict.Visibility = Visibility.Visible;
                return;
            }

            if (!HotkeyService.Instance.TestGlobalHotkeyAvailability(_mainWindowModifiers, _mainWindowKey, out string globalErr))
            {
                tbMainWindowHotkeyConflict.Text = globalErr ?? "该快捷键已被系统或其他程序占用";
                tbMainWindowHotkeyConflict.Visibility = Visibility.Visible;
                return;
            }

            tbMainWindowHotkeyConflict.Text = "";
            tbMainWindowHotkeyConflict.Visibility = Visibility.Collapsed;
        }

        private List<string> CheckAllHotkeyConflicts()
        {
            var conflicts = new List<string>();

            // 1. Panel vs MainWindow
            if (!string.IsNullOrWhiteSpace(_panelKey) && !string.IsNullOrWhiteSpace(_mainWindowKey))
            {
                if (HotkeyService.AreHotkeysEqual(_panelModifiers, _panelKey, _mainWindowModifiers, _mainWindowKey))
                {
                    conflicts.Add($"• 【唤醒动作面板快捷键】与【打开主界面快捷键】({HotkeyService.FormatHotkey(_panelModifiers, _panelKey)})");
                }
            }

            // 2. Panel vs Actions
            if (!string.IsNullOrWhiteSpace(_panelKey) && _settings.Actions != null)
            {
                foreach (var action in _settings.Actions)
                {
                    if (!string.IsNullOrWhiteSpace(action.HotkeyKey) && HotkeyService.AreHotkeysEqual(_panelModifiers, _panelKey, action.HotkeyModifiers, action.HotkeyKey))
                    {
                        conflicts.Add($"• 【唤醒动作面板快捷键】与动作【{action.Name}】({HotkeyService.FormatHotkey(action.HotkeyModifiers, action.HotkeyKey)})");
                    }
                }
            }

            // 3. MainWindow vs Actions
            if (!string.IsNullOrWhiteSpace(_mainWindowKey) && _settings.Actions != null)
            {
                foreach (var action in _settings.Actions)
                {
                    if (!string.IsNullOrWhiteSpace(action.HotkeyKey) && HotkeyService.AreHotkeysEqual(_mainWindowModifiers, _mainWindowKey, action.HotkeyModifiers, action.HotkeyKey))
                    {
                        conflicts.Add($"• 【打开主界面快捷键】与动作【{action.Name}】({HotkeyService.FormatHotkey(action.HotkeyModifiers, action.HotkeyKey)})");
                    }
                }
            }

            // 4. Actions vs Actions
            if (_settings.Actions != null)
            {
                for (int i = 0; i < _settings.Actions.Count; i++)
                {
                    var a1 = _settings.Actions[i];
                    if (string.IsNullOrWhiteSpace(a1.HotkeyKey)) continue;

                    for (int j = i + 1; j < _settings.Actions.Count; j++)
                    {
                        var a2 = _settings.Actions[j];
                        if (string.IsNullOrWhiteSpace(a2.HotkeyKey)) continue;

                        if (HotkeyService.AreHotkeysEqual(a1.HotkeyModifiers, a1.HotkeyKey, a2.HotkeyModifiers, a2.HotkeyKey))
                        {
                            conflicts.Add($"• 动作【{a1.Name}】与动作【{a2.Name}】({HotkeyService.FormatHotkey(a1.HotkeyModifiers, a1.HotkeyKey)})");
                        }
                    }
                }
            }

            return conflicts;
        }

        private static bool IsModifier(Key key)
        {
            return key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt
                || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin;
        }

        private static string GetModifiersString()
        {
            var parts = new List<string>();
            if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl)) parts.Add("Ctrl");
            if (Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt)) parts.Add("Alt");
            if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)) parts.Add("Shift");
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("Win");
            return string.Join("+", parts);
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
            ValidatePanelHotkeyConflict();
            ValidateMainWindowHotkeyConflict();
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
            ValidatePanelHotkeyConflict();
            ValidateMainWindowHotkeyConflict();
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
            ValidatePanelHotkeyConflict();
            ValidateMainWindowHotkeyConflict();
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

        private void ChkEnableSelectionToolbar_Click(object sender, RoutedEventArgs e)
        {
            UpdateSelectionToolbarControlStates();
        }

        private void RbScope_CheckedChanged(object sender, RoutedEventArgs e)
        {
            UpdateSelectionToolbarControlStates();
        }

        private void TxtSelectionToolbarAutoHideSeconds_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateAutoHideTip();
        }

        private void UpdateAutoHideTip()
        {
            if (tbSelectionToolbarAutoHideTip == null) return;
            int sec = 3;
            if (txtSelectionToolbarAutoHideSeconds != null && int.TryParse(txtSelectionToolbarAutoHideSeconds.Text?.Trim(), out int parsed) && parsed > 0)
            {
                sec = parsed;
            }
            tbSelectionToolbarAutoHideTip.Text = $"工具条弹出后，鼠标移开超过 {sec} 秒未操作将自动隐藏。";
        }

        private void UpdateSelectionToolbarControlStates()
        {
            bool isSelectionEnabled = chkEnableSelectionToolbar?.IsChecked == true;
            if (tbSelectionToolbarCopy != null)
                tbSelectionToolbarCopy.IsEnabled = isSelectionEnabled;
            if (cmbSelectionToolbarCopy != null)
                cmbSelectionToolbarCopy.IsEnabled = isSelectionEnabled;

            if (rbScopeAll != null) rbScopeAll.IsEnabled = isSelectionEnabled;
            if (rbScopeInclude != null) rbScopeInclude.IsEnabled = isSelectionEnabled;
            if (rbScopeExclude != null) rbScopeExclude.IsEnabled = isSelectionEnabled;

            bool isCustomScope = isSelectionEnabled && (rbScopeInclude?.IsChecked == true || rbScopeExclude?.IsChecked == true);
            if (txtSelectionAppScopeApps != null)
                txtSelectionAppScopeApps.IsEnabled = isCustomScope;
            if (btnSelectApps != null)
                btnSelectApps.IsEnabled = isCustomScope;

            if (txtSelectionToolbarAutoHideSeconds != null)
                txtSelectionToolbarAutoHideSeconds.IsEnabled = isSelectionEnabled;
            if (tbSelectionToolbarAutoHideTip != null)
                tbSelectionToolbarAutoHideTip.IsEnabled = isSelectionEnabled;
        }

        private void BtnSelectApps_Click(object sender, RoutedEventArgs e)
        {
            string currentText = txtSelectionAppScopeApps.Text ?? "";
            var dialog = new AppSelectionWindow(currentText)
            {
                Owner = this
            };

            if (dialog.ShowDialog() == true && dialog.SelectedProcessNames != null)
            {
                if (dialog.ResultMode == AppSelectionResultMode.Replace)
                {
                    txtSelectionAppScopeApps.Text = string.Join("\n", dialog.SelectedProcessNames);
                }
                else
                {
                    var existingItems = (txtSelectionAppScopeApps.Text ?? "")
                        .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => s.Trim())
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToList();

                    var newSet = new HashSet<string>(existingItems, StringComparer.OrdinalIgnoreCase);
                    foreach (var app in dialog.SelectedProcessNames)
                    {
                        newSet.Add(app);
                    }

                    txtSelectionAppScopeApps.Text = string.Join("\n", newSet);
                }
            }
        }

        private void BtnBackupConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var configFile = SettingsService.Instance.SettingsFilePath;
                if (!File.Exists(configFile))
                {
                    SettingsService.Instance.Save(_settings);
                }

                var saveDialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "备份配置文件",
                    Filter = "JSON 文件 (*.json)|*.json",
                    FileName = $"AIHelper_settings_backup_{DateTime.Now:yyyyMMdd_HHmmss}.json",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };

                if (saveDialog.ShowDialog() == true)
                {
                    File.Copy(configFile, saveDialog.FileName, true);
                    MessageBox.Show("配置备份成功！", "配置管理", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"备份配置失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnRestoreConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var openDialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "恢复配置文件",
                    Filter = "JSON 文件 (*.json)|*.json",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };

                if (openDialog.ShowDialog() == true)
                {
                    var result = MessageBox.Show(
                        "恢复配置将覆盖当前所有设置，是否继续？",
                        "确认恢复",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (result == MessageBoxResult.Yes)
                    {
                        var configFile = SettingsService.Instance.SettingsFilePath;
                        File.Copy(openDialog.FileName, configFile, true);
                        _settings = SettingsService.Instance.Load();
                        LoadSettings();
                        MessageBox.Show("配置恢复成功！", "配置管理", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"恢复配置失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnOpenConfigDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var configDir = SettingsService.Instance.GetSettingsDirectory();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = configDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开配置目录失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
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

            _settings.PanelHotkeyModifiers = _panelModifiers;
            _settings.PanelHotkeyKey = _panelKey;
            _settings.MainWindowHotkeyModifiers = _mainWindowModifiers;
            _settings.MainWindowHotkeyKey = _mainWindowKey;

            var conflicts = CheckAllHotkeyConflicts();
            if (conflicts.Count > 0)
            {
                MessageBox.Show(
                    "快捷键设置存在冲突，请修正后再保存：\n\n" + string.Join("\n", conflicts),
                    "快捷键冲突",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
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

            _settings.EnableSelectionToolbar = chkEnableSelectionToolbar.IsChecked == true;

            int copyMode = 0;
            if (cbiCopyFirst.IsSelected) copyMode = 1;
            else if (cbiCopyLast.IsSelected) copyMode = 2;
            _settings.SelectionToolbarCopyMode = copyMode;

            if (int.TryParse(txtSelectionToolbarAutoHideSeconds.Text?.Trim(), out var autoHideSec) && autoHideSec > 0)
            {
                _settings.SelectionToolbarAutoHideSeconds = autoHideSec;
            }
            else
            {
                _settings.SelectionToolbarAutoHideSeconds = 3;
            }

            int appScopeMode = 0;
            if (rbScopeInclude.IsChecked == true) appScopeMode = 1;
            else if (rbScopeExclude.IsChecked == true) appScopeMode = 2;
            _settings.SelectionAppScopeMode = appScopeMode;
            _settings.SelectionAppScopeApps = txtSelectionAppScopeApps.Text?.Trim() ?? "";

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

