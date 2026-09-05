using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using AIHelper.Models;
using AIHelper.Services;

namespace AIHelper.Views
{
    public partial class ProviderEditWindow : Window
    {
        private readonly AiProvider _provider;
        private readonly string _proxyServer;
        private readonly List<AiModel> _configuredModels = new List<AiModel>();
        private CancellationTokenSource _modelsCts;
        private string _lastProtocol;
        private bool _initializing;

        public ProviderEditWindow(AiProvider provider, string proxyServer)
        {
            InitializeComponent();
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _proxyServer = proxyServer;
            _lastProtocol = AiProviderProtocols.Normalize(provider.Protocol);
            _initializing = true;

            txtName.Text = provider.Name ?? "";
            txtBaseUrl.Text = provider.BaseUrl ?? AiProviderProtocols.GetDefaultBaseUrl(_lastProtocol);
            txtApiKey.Password = provider.ApiKey ?? "";
            txtCustomHeaders.Text = AiProvider.FormatHeaders(provider.CustomHeaders);
            cmbProtocol.SelectedValue = _lastProtocol;

            foreach (var model in provider.Models ?? new List<AiModel>())
            {
                AddConfiguredModel(model.Id, model.Name, model.Protocol);
            }
            if (!string.IsNullOrWhiteSpace(provider.Model) &&
                !_configuredModels.Any(model => string.Equals(model.Id, provider.Model, StringComparison.OrdinalIgnoreCase)))
            {
                AddConfiguredModel(provider.Model, provider.Model, provider.Protocol);
            }
            RefreshConfiguredModels(provider.Model);
            UpdateProtocolHint();
            _initializing = false;
        }

        private AiProvider ReadForm(out string headerError)
        {
            var protocol = cmbProtocol.SelectedValue as string;
            if (string.IsNullOrWhiteSpace(protocol)) protocol = _provider.Protocol;
            var selectedModel = cmbActiveModel.SelectedItem as AiModel;
            var headers = AiProvider.ParseHeaders(txtCustomHeaders.Text, out headerError);
            return new AiProvider
            {
                Id = _provider.Id,
                Name = txtName.Text?.Trim(),
                Protocol = protocol,
                BaseUrl = txtBaseUrl.Text?.Trim(),
                ApiKey = txtApiKey.Password?.Trim(),
                Model = selectedModel?.Id ?? _configuredModels.FirstOrDefault()?.Id,
                Models = _configuredModels.Select(model => model.Clone()).ToList(),
                CustomHeaders = headers,
                IsActive = _provider.IsActive
            };
        }

        private static string Validate(AiProvider provider, bool requireModel)
        {
            if (requireModel && string.IsNullOrWhiteSpace(provider.Name)) return "名称不能为空。";
            if (!Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo)) return "Base URL 必须是有效的 HTTP 或 HTTPS 地址，且不能包含用户名或密码。";
            if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback &&
                !string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
                return "为避免 API Key 明文传输，远程地址必须使用 HTTPS；本机地址可使用 HTTP。";
            var protocol = AiProviderProtocols.Normalize(provider.Protocol);
            if ((protocol == AiProviderProtocols.Anthropic || protocol == AiProviderProtocols.Gemini) && string.IsNullOrWhiteSpace(provider.ApiKey))
                return protocol + "协议需要填写 API Key。";
            if (requireModel && string.IsNullOrWhiteSpace(provider.Model)) return "请先获取并添加一个模型。";
            return null;
        }

        private async void BtnFetchModels_Click(object sender, RoutedEventArgs e)
        {
            if (_modelsCts != null) return;
            var candidate = ReadForm(out var headerError);
            if (!string.IsNullOrEmpty(headerError))
            {
                ShowTestResult(headerError, false);
                return;
            }
            var error = Validate(candidate, false);
            if (error != null)
            {
                ShowTestResult(error, false);
                return;
            }

            _modelsCts = new CancellationTokenSource();
            btnFetchModels.IsEnabled = false;
            btnTest.IsEnabled = false;
            txtTestResult.Foreground = new SolidColorBrush(Color.FromRgb(168, 175, 183));
            txtTestResult.Text = "正在获取模型列表...";
            try
            {
                using (var service = new AiClientService(_proxyServer))
                {
                    var models = await service.GetModelsAsync(candidate, _modelsCts.Token);
                    lstAvailableModels.ItemsSource = null;
                    lstAvailableModels.ItemsSource = models;
                    if (models.Count == 0)
                    {
                        ShowTestResult("远端没有返回可用模型，请检查权限、Endpoint 或协议设置。", false);
                    }
                    else
                    {
                        ShowTestResult("已获取 " + models.Count + " 个模型，请选择后添加。", true);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                ShowTestResult("获取模型列表已取消。", false);
            }
            catch (Exception ex)
            {
                ShowTestResult(ex.Message, false);
            }
            finally
            {
                _modelsCts.Dispose();
                _modelsCts = null;
                btnFetchModels.IsEnabled = true;
                btnTest.IsEnabled = true;
            }
        }

        private async void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            if (_modelsCts != null) return;
            var candidate = ReadForm(out var headerError);
            if (!string.IsNullOrEmpty(headerError))
            {
                ShowTestResult(headerError, false);
                return;
            }
            var error = Validate(candidate, false);
            if (error != null)
            {
                ShowTestResult(error, false);
                return;
            }

            btnTest.IsEnabled = false;
            btnFetchModels.IsEnabled = false;
            txtTestResult.Foreground = new SolidColorBrush(Color.FromRgb(168, 175, 183));
            txtTestResult.Text = "正在连接...";
            try
            {
                using (var service = new AiClientService(_proxyServer))
                {
                    await service.TestConnectionAsync(candidate, CancellationToken.None);
                }
                ShowTestResult("连接成功，提供商已响应模型列表请求。", true);
            }
            catch (Exception ex)
            {
                ShowTestResult(ex.Message, false);
            }
            finally
            {
                btnTest.IsEnabled = true;
                btnFetchModels.IsEnabled = true;
            }
        }

        private void BtnAddSelectedModels_Click(object sender, RoutedEventArgs e)
        {
            var selected = lstAvailableModels.SelectedItems.Cast<AiModel>().ToList();
            if (selected.Count == 0)
            {
                ShowTestResult("请先从可用模型中选择至少一个模型。", false);
                return;
            }

            AiModel firstAdded = null;
            foreach (var model in selected)
            {
                if (_configuredModels.Any(existing => string.Equals(existing.Id, model.Id, StringComparison.OrdinalIgnoreCase))) continue;
                var clone = model.Clone();
                clone.Protocol = AiProviderProtocols.Normalize(cmbProtocol.SelectedValue as string);
                _configuredModels.Add(clone);
                firstAdded = firstAdded ?? clone;
            }
            RefreshConfiguredModels(firstAdded?.Id ?? (cmbActiveModel.SelectedItem as AiModel)?.Id);
            ShowTestResult(firstAdded == null ? "所选模型已经配置，无需重复添加。" : "已添加所选模型。", firstAdded != null);
        }

        private void BtnAddCustomModel_Click(object sender, RoutedEventArgs e)
        {
            var id = txtCustomModel.Text?.Trim();
            if (string.IsNullOrWhiteSpace(id))
            {
                ShowTestResult("请输入模型 ID。", false);
                return;
            }
            if (_configuredModels.Any(model => string.Equals(model.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                ShowTestResult("该模型已经配置。", false);
                return;
            }
            var protocol = AiProviderProtocols.Normalize(cmbProtocol.SelectedValue as string);
            _configuredModels.Add(new AiModel { Id = id, Name = id, Protocol = protocol });
            txtCustomModel.Clear();
            RefreshConfiguredModels(id);
            ShowTestResult("已添加模型。", true);
        }

        private void BtnRemoveModel_Click(object sender, RoutedEventArgs e)
        {
            var selected = cmbActiveModel.SelectedItem as AiModel;
            if (selected == null) return;
            _configuredModels.Remove(selected);
            RefreshConfiguredModels(_configuredModels.FirstOrDefault()?.Id);
            ShowTestResult("已移除模型。", true);
        }

        private void CmbActiveModel_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            btnRemoveModel.IsEnabled = cmbActiveModel.SelectedItem != null;
        }

        private void CmbProtocol_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_initializing) return;
            var protocol = AiProviderProtocols.Normalize(cmbProtocol.SelectedValue as string);
            var previousDefault = AiProviderProtocols.GetDefaultBaseUrl(_lastProtocol);
            if (string.IsNullOrWhiteSpace(txtBaseUrl.Text) || string.Equals(txtBaseUrl.Text.TrimEnd('/'), previousDefault.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                txtBaseUrl.Text = AiProviderProtocols.GetDefaultBaseUrl(protocol);
            foreach (var model in _configuredModels) model.Protocol = protocol;
            _lastProtocol = protocol;
            UpdateProtocolHint();
        }

        private void UpdateProtocolHint()
        {
            var protocol = AiProviderProtocols.Normalize(cmbProtocol.SelectedValue as string ?? _provider.Protocol);
            switch (protocol)
            {
                case AiProviderProtocols.Anthropic:
                    txtEndpointHint.Text = "Anthropic 使用 Base URL + /messages 和 /models，并通过 x-api-key 鉴权。建议填写 https://api.anthropic.com/v1。";
                    break;
                case AiProviderProtocols.Gemini:
                    txtEndpointHint.Text = "Gemini 使用 Base URL + /models/{model}:streamGenerateContent，并通过 x-goog-api-key 鉴权。建议填写 https://generativelanguage.googleapis.com/v1beta。";
                    break;
                case AiProviderProtocols.Responses:
                    txtEndpointHint.Text = "Responses 协议使用 Base URL + /responses 和 /models，并通过 Bearer Token 鉴权。建议填写 https://api.openai.com/v1。";
                    break;
                default:
                    txtEndpointHint.Text = "OpenAI 兼容协议会自动请求 Base URL + /chat/completions 和 /models，也可以填写完整端点。远程地址请使用 HTTPS。";
                    break;
            }
        }

        private void RefreshConfiguredModels(string selectedId)
        {
            cmbActiveModel.ItemsSource = null;
            cmbActiveModel.ItemsSource = _configuredModels;
            cmbActiveModel.SelectedItem = _configuredModels.FirstOrDefault(model => string.Equals(model.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? _configuredModels.FirstOrDefault();
            btnRemoveModel.IsEnabled = cmbActiveModel.SelectedItem != null;
        }

        private void AddConfiguredModel(string id, string name, string protocol)
        {
            if (string.IsNullOrWhiteSpace(id) || _configuredModels.Any(model => string.Equals(model.Id, id, StringComparison.OrdinalIgnoreCase))) return;
            _configuredModels.Add(new AiModel
            {
                Id = id.Trim(),
                Name = string.IsNullOrWhiteSpace(name) ? id.Trim() : name.Trim(),
                Protocol = AiProviderProtocols.Normalize(string.IsNullOrWhiteSpace(protocol) ? _provider.Protocol : protocol)
            });
        }

        private void ShowTestResult(string message, bool success)
        {
            txtTestResult.Foreground = new SolidColorBrush(success
                ? Color.FromRgb(96, 165, 250)
                : Color.FromRgb(255, 142, 132));
            txtTestResult.Text = message;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var candidate = ReadForm(out var headerError);
            if (!string.IsNullOrEmpty(headerError))
            {
                MessageBox.Show(headerError, "提供商", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var error = Validate(candidate, true);
            if (error != null)
            {
                MessageBox.Show(error, "提供商", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _provider.Name = candidate.Name;
            _provider.Protocol = candidate.Protocol;
            _provider.BaseUrl = candidate.BaseUrl;
            _provider.ApiKey = candidate.ApiKey;
            _provider.CustomHeaders = candidate.CustomHeaders;
            _provider.Models = candidate.Models;
            _provider.Model = candidate.Model;
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _modelsCts?.Cancel();
            DialogResult = false;
            Close();
        }
    }
}
