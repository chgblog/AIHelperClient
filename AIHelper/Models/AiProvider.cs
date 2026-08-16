using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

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
                IsActive = IsActive
            };
        }

        private static string Protect(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var bytes = Encoding.UTF8.GetBytes(value);
            var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(protectedBytes);
        }

        private static string Unprotect(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!value.StartsWith("dpapi:", StringComparison.Ordinal)) return value;
            try
            {
                var bytes = Convert.FromBase64String(value.Substring(6));
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser));
            }
            catch
            {
                return "";
            }
        }

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AIHelper.Client.ProviderKey.v1");
    }
}
