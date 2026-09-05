using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using AIHelper.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AIHelper.Models
{
    public class AiProvider : INotifyPropertyChanged
    {
        private string _id = Guid.NewGuid().ToString();
        private string _name;
        private string _baseUrl;
        private string _apiKey;
        private string _model;
        private string _protocol = AiProviderProtocols.OpenAi;
        private List<AiModel> _models = new List<AiModel>();
        private Dictionary<string, string> _customHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private bool _isActive;

        public string Id { get => _id; set => Set(ref _id, value); }
        public string Name { get => _name; set => Set(ref _name, value); }
        public string BaseUrl { get => _baseUrl; set => Set(ref _baseUrl, value); }
        [JsonIgnore]
        public string ApiKey { get => _apiKey; set => Set(ref _apiKey, value); }

        [JsonProperty("ApiKey")]
        public string ProtectedApiKey
        {
            get => Protect(_apiKey);
            set => _apiKey = Unprotect(value);
        }
        public string Protocol { get => _protocol; set => Set(ref _protocol, AiProviderProtocols.Normalize(value)); }
        public string Model { get => _model; set => Set(ref _model, value); }
        public List<AiModel> Models { get => _models; set => Set(ref _models, value ?? new List<AiModel>()); }

        [JsonProperty("CustomHeaders")]
        public Dictionary<string, string> CustomHeaders
        {
            get => _customHeaders;
            set => Set(ref _customHeaders, value != null
                ? new Dictionary<string, string>(value, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        }

        public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public AiProvider Clone()
        {
            return new AiProvider
            {
                Id = Id,
                Name = Name,
                BaseUrl = BaseUrl,
                ApiKey = ApiKey,
                Protocol = Protocol,
                Model = Model,
                Models = Models?.Select(model => model.Clone()).ToList() ?? new List<AiModel>(),
                CustomHeaders = CustomHeaders != null
                    ? new Dictionary<string, string>(CustomHeaders, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                IsActive = IsActive
            };
        }

        public static Dictionary<string, string> ParseHeaders(string text, out string error)
        {
            error = null;
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(text)) return result;

            var trimmed = text.Trim();
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
            {
                try
                {
                    var jobj = JObject.Parse(trimmed);
                    foreach (var prop in jobj.Properties())
                    {
                        var key = prop.Name?.Trim();
                        if (string.IsNullOrWhiteSpace(key))
                        {
                            error = "请求头名称不能为空。";
                            return result;
                        }
                        if (key.Any(c => char.IsWhiteSpace(c) || c > 127 || char.IsControl(c)))
                        {
                            error = $"请求头名称包含无效字符：\"{key}\"。";
                            return result;
                        }
                        result[key] = prop.Value?.ToString() ?? "";
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    error = "JSON 格式请求头解析失败：" + ex.Message;
                    return result;
                }
            }

            var lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith("//"))
                    continue;

                var colonIndex = line.IndexOf(':');
                if (colonIndex <= 0)
                {
                    error = $"第 {i + 1} 行请求头格式错误：\"{line}\"，格式应为“Header-Name: Header-Value”。";
                    return result;
                }

                var key = line.Substring(0, colonIndex).Trim();
                var value = line.Substring(colonIndex + 1).Trim();

                if (string.IsNullOrEmpty(key))
                {
                    error = $"第 {i + 1} 行请求头名称不能为空。";
                    return result;
                }

                if (key.Any(c => char.IsWhiteSpace(c) || c > 127 || char.IsControl(c)))
                {
                    error = $"第 {i + 1} 行请求头名称包含无效字符：\"{key}\"。";
                    return result;
                }

                result[key] = value;
            }

            return result;
        }

        public static string FormatHeaders(IDictionary<string, string> headers)
        {
            if (headers == null || headers.Count == 0) return "";
            return string.Join(Environment.NewLine, headers.Select(kv => $"{kv.Key}: {kv.Value}"));
        }

        private static string Protect(string value)
        {
            return SecretProtectionService.Protect(value);
        }

        private static string Unprotect(string value)
        {
            return SecretProtectionService.Unprotect(value);
        }
    }
}
