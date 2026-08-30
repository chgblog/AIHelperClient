using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AIHelper.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AIHelper.Services
{
    public sealed class AiClientService : IDisposable
    {
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(2);
        private const int MaxResponseCharacters = 8 * 1024 * 1024;
        private const int MaxSseLineCharacters = 2 * 1024 * 1024;
        private const int MaxErrorCharacters = 4096;
        private readonly HttpClient _httpClient;

        static AiClientService()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch (Exception ex)
            {
                Logger.LogWarning("设置 ServicePointManager.SecurityProtocol 失败: " + ex.Message);
            }
        }

        public AiClientService(string proxyServer = null)
        {
            var handler = new HttpClientHandler
            {
                // Do not forward credentials to an unexpected redirect target.
                AllowAutoRedirect = false,
                UseCookies = false,
                CheckCertificateRevocationList = true
            };
            var resolvedProxy = ResolveProxyServer(proxyServer);
            if (!string.IsNullOrWhiteSpace(resolvedProxy))
            {
                if (!Uri.TryCreate(resolvedProxy.Trim(), UriKind.Absolute, out var proxyUri) ||
                    (proxyUri.Scheme != Uri.UriSchemeHttp && proxyUri.Scheme != Uri.UriSchemeHttps) ||
                    !string.IsNullOrEmpty(proxyUri.UserInfo))
                {
                    throw new ArgumentException("代理地址必须是有效的 HTTP/HTTPS 地址，且不能包含用户名或密码。", nameof(proxyServer));
                }
                var webProxy = new WebProxy(proxyUri)
                {
                    BypassProxyOnLocal = true
                };
                handler.Proxy = webProxy;
                handler.UseProxy = true;
            }
            _httpClient = new HttpClient(handler) { Timeout = RequestTimeout };
        }

        private static string ResolveProxyServer(string explicitProxy)
        {
            if (!string.IsNullOrWhiteSpace(explicitProxy)) return explicitProxy;

            // Fallback to standard environment variables if not configured explicitly
            var envProxy = Environment.GetEnvironmentVariable("HTTPS_PROXY")
                ?? Environment.GetEnvironmentVariable("https_proxy")
                ?? Environment.GetEnvironmentVariable("ALL_PROXY")
                ?? Environment.GetEnvironmentVariable("all_proxy")
                ?? Environment.GetEnvironmentVariable("HTTP_PROXY")
                ?? Environment.GetEnvironmentVariable("http_proxy");

            return string.IsNullOrWhiteSpace(envProxy) ? null : envProxy.Trim();
        }

        public Task<string> StreamCompletionAsync(
            AiProvider provider,
            IEnumerable<ChatMessage> messages,
            Action<string> onDelta,
            CancellationToken cancellationToken)
        {
            switch (AiProviderProtocols.Normalize(provider?.Protocol))
            {
                case AiProviderProtocols.Anthropic:
                    return StreamAnthropicCompletionAsync(provider, messages, onDelta, cancellationToken);
                case AiProviderProtocols.Gemini:
                    return StreamGeminiCompletionAsync(provider, messages, onDelta, cancellationToken);
                default:
                    return StreamOpenAiCompletionAsync(provider, messages, onDelta, cancellationToken);
            }
        }

        public async Task<List<AiModel>> GetModelsAsync(AiProvider provider, CancellationToken cancellationToken)
        {
            ValidateProvider(provider, false);
            switch (AiProviderProtocols.Normalize(provider.Protocol))
            {
                case AiProviderProtocols.Anthropic:
                    return await GetAnthropicModelsAsync(provider, cancellationToken).ConfigureAwait(false);
                case AiProviderProtocols.Gemini:
                    return await GetGeminiModelsAsync(provider, cancellationToken).ConfigureAwait(false);
                default:
                    return await GetOpenAiModelsAsync(provider, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task TestConnectionAsync(AiProvider provider, CancellationToken cancellationToken)
        {
            await GetModelsAsync(provider, cancellationToken).ConfigureAwait(false);
        }

        private async Task<string> StreamOpenAiCompletionAsync(
            AiProvider provider,
            IEnumerable<ChatMessage> messages,
            Action<string> onDelta,
            CancellationToken cancellationToken)
        {
            ValidateProvider(provider, true);
            var payload = new
            {
                model = provider.Model.Trim(),
                messages = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
                stream = true
            };
            using (var request = CreatePostRequest(provider, ResolveOpenAiChatEndpoint(provider.BaseUrl), payload))
            using (var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                await EnsureSuccessAsync(response).ConfigureAwait(false);
                return await ReadStreamingResponseAsync(response, onDelta, ExtractOpenAiDelta, ExtractOpenAiContent, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<string> StreamAnthropicCompletionAsync(
            AiProvider provider,
            IEnumerable<ChatMessage> messages,
            Action<string> onDelta,
            CancellationToken cancellationToken)
        {
            ValidateProvider(provider, true);
            var messageList = messages?.ToList() ?? new List<ChatMessage>();
            var system = string.Join("\n\n", messageList.Where(message => string.Equals(message.Role, "system", StringComparison.OrdinalIgnoreCase)).Select(message => message.Content));
            var payload = new
            {
                model = provider.Model.Trim(),
                max_tokens = 4096,
                system = string.IsNullOrWhiteSpace(system) ? null : system,
                messages = messageList
                    .Where(message => !string.Equals(message.Role, "system", StringComparison.OrdinalIgnoreCase))
                    .Select(message => new
                    {
                        role = string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                        content = message.Content
                    }).ToArray(),
                stream = true
            };
            using (var request = CreatePostRequest(provider, ResolveAnthropicMessagesEndpoint(provider.BaseUrl), payload))
            using (var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                await EnsureSuccessAsync(response).ConfigureAwait(false);
                return await ReadStreamingResponseAsync(response, onDelta, ExtractAnthropicDelta, ExtractAnthropicContent, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<string> StreamGeminiCompletionAsync(
            AiProvider provider,
            IEnumerable<ChatMessage> messages,
            Action<string> onDelta,
            CancellationToken cancellationToken)
        {
            ValidateProvider(provider, true);
            var messageList = messages?.ToList() ?? new List<ChatMessage>();
            var system = messageList.FirstOrDefault(message => string.Equals(message.Role, "system", StringComparison.OrdinalIgnoreCase));
            var payload = new
            {
                systemInstruction = system == null ? null : new
                {
                    parts = new[] { new { text = system.Content ?? "" } }
                },
                contents = messageList
                    .Where(message => !string.Equals(message.Role, "system", StringComparison.OrdinalIgnoreCase))
                    .Select(message => new
                    {
                        role = string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user",
                        parts = new[] { new { text = message.Content ?? "" } }
                    }).ToArray()
            };
            using (var request = CreatePostRequest(provider, ResolveGeminiGenerateEndpoint(provider.BaseUrl, provider.Model), payload))
            using (var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                await EnsureSuccessAsync(response).ConfigureAwait(false);
                return await ReadStreamingResponseAsync(response, onDelta, ExtractGeminiContent, ExtractGeminiContent, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<List<AiModel>> GetOpenAiModelsAsync(AiProvider provider, CancellationToken cancellationToken)
        {
            var root = await GetJsonAsync(provider, ResolveOpenAiModelsEndpoint(provider.BaseUrl), cancellationToken).ConfigureAwait(false);
            return ParseModels(root["data"] as JArray, provider.Protocol, "id", "id");
        }

        private async Task<List<AiModel>> GetAnthropicModelsAsync(AiProvider provider, CancellationToken cancellationToken)
        {
            var root = await GetJsonAsync(provider, ResolveAnthropicModelsEndpoint(provider.BaseUrl), cancellationToken).ConfigureAwait(false);
            return ParseModels(root["data"] as JArray, provider.Protocol, "id", "display_name");
        }

        private async Task<List<AiModel>> GetGeminiModelsAsync(AiProvider provider, CancellationToken cancellationToken)
        {
            var root = await GetJsonAsync(provider, ResolveGeminiModelsEndpoint(provider.BaseUrl), cancellationToken).ConfigureAwait(false);
            var result = new List<AiModel>();
            var models = root["models"] as JArray;
            if (models == null) return result;

            foreach (var token in models.OfType<JObject>())
            {
                var methods = token["supportedGenerationMethods"] as JArray;
                if (methods != null && !methods.Any(method => string.Equals((string)method, "generateContent", StringComparison.OrdinalIgnoreCase))) continue;
                var rawId = (string)token["name"];
                if (string.IsNullOrWhiteSpace(rawId)) continue;
                var id = rawId.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? rawId.Substring(7) : rawId;
                AddModel(result, id, (string)token["displayName"] ?? id, provider.Protocol);
            }
            return result;
        }

        private async Task<JObject> GetJsonAsync(AiProvider provider, string endpoint, CancellationToken cancellationToken)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint))
            {
                ApplyHeaders(request, provider);
                using (var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    await EnsureSuccessAsync(response).ConfigureAwait(false);
                    var body = await ReadContentAsync(response.Content, MaxResponseCharacters, cancellationToken).ConfigureAwait(false);
                    try
                    {
                        return JObject.Parse(body);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("模型列表响应格式无效。", ex);
                    }
                }
            }
        }

        private static List<AiModel> ParseModels(JArray items, string protocol, string idProperty, string nameProperty)
        {
            var result = new List<AiModel>();
            if (items == null) return result;
            foreach (var item in items.OfType<JObject>())
            {
                var id = (string)item[idProperty];
                if (string.IsNullOrWhiteSpace(id)) continue;
                AddModel(result, id, (string)item[nameProperty] ?? id, protocol);
            }
            return result;
        }

        private static void AddModel(List<AiModel> models, string id, string name, string protocol)
        {
            if (models.Any(model => string.Equals(model.Id, id, StringComparison.OrdinalIgnoreCase))) return;
            models.Add(new AiModel
            {
                Id = id.Trim(),
                Name = string.IsNullOrWhiteSpace(name) ? id.Trim() : name.Trim(),
                Protocol = AiProviderProtocols.Normalize(protocol)
            });
        }

        private HttpRequestMessage CreatePostRequest(AiProvider provider, string endpoint, object payload)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json")
            };
            ApplyHeaders(request, provider);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return request;
        }

        private static void ApplyHeaders(HttpRequestMessage request, AiProvider provider)
        {
            var apiKey = provider.ApiKey?.Trim();
            switch (AiProviderProtocols.Normalize(provider.Protocol))
            {
                case AiProviderProtocols.Anthropic:
                    request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
                    request.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
                    break;
                case AiProviderProtocols.Gemini:
                    request.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);
                    break;
                default:
                    if (!string.IsNullOrWhiteSpace(apiKey)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    break;
            }
            request.Headers.UserAgent.ParseAdd("AIHelper-Client/1.0");
        }

        private static void ValidateProvider(AiProvider provider, bool requireModel)
        {
            if (provider == null) throw new InvalidOperationException("请先配置并选择一个 AI 提供商。");
            if (!Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidOperationException("提供商 Base URL 无效。");
            if (uri.Scheme == Uri.UriSchemeHttp && !IsLocalEndpoint(uri))
                throw new InvalidOperationException("为避免 API Key 明文传输，远程提供商必须使用 HTTPS；本机地址可使用 HTTP。");
            var protocol = AiProviderProtocols.Normalize(provider.Protocol);
            if ((protocol == AiProviderProtocols.Anthropic || protocol == AiProviderProtocols.Gemini) && string.IsNullOrWhiteSpace(provider.ApiKey))
                throw new InvalidOperationException(protocol + "协议需要填写 API Key。");
            if (requireModel && string.IsNullOrWhiteSpace(provider.Model)) throw new InvalidOperationException("提供商模型不能为空。");
        }

        private static string ResolveOpenAiChatEndpoint(string baseUrl) => ResolveResourceEndpoint(baseUrl, "/chat/completions");

        private static string ResolveOpenAiModelsEndpoint(string baseUrl)
        {
            var value = TrimBaseUrl(baseUrl);
            if (value.EndsWith("/models", StringComparison.OrdinalIgnoreCase)) return value;
            if (value.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0, value.Length - "/chat/completions".Length);
            return value + "/models";
        }

        private static string ResolveAnthropicMessagesEndpoint(string baseUrl) => ResolveResourceEndpoint(EnsureVendorVersionPath(baseUrl, "anthropic.com", "v1"), "/messages");
        private static string ResolveAnthropicModelsEndpoint(string baseUrl)
        {
            var value = EnsureVendorVersionPath(baseUrl, "anthropic.com", "v1");
            if (value.EndsWith("/models", StringComparison.OrdinalIgnoreCase)) return value;
            if (value.EndsWith("/messages", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - "/messages".Length);
            return value + "/models";
        }

        private static string ResolveGeminiModelsEndpoint(string baseUrl) => ResolveResourceEndpoint(EnsureVendorVersionPath(baseUrl, "generativelanguage.googleapis.com", "v1beta"), "/models");

        private static string ResolveGeminiGenerateEndpoint(string baseUrl, string model)
        {
            var value = EnsureVendorVersionPath(baseUrl, "generativelanguage.googleapis.com", "v1beta");
            if (value.EndsWith("/models", StringComparison.OrdinalIgnoreCase)) value = value.Substring(0, value.Length - "/models".Length);
            var modelId = model?.Trim() ?? "";
            if (modelId.StartsWith("models/", StringComparison.OrdinalIgnoreCase)) modelId = modelId.Substring(7);
            return value + "/models/" + Uri.EscapeDataString(modelId) + ":streamGenerateContent?alt=sse";
        }

        private static string ResolveResourceEndpoint(string baseUrl, string resource)
        {
            var value = TrimBaseUrl(baseUrl);
            if (value.EndsWith(resource, StringComparison.OrdinalIgnoreCase)) return value;
            return value + resource;
        }

        private static string TrimBaseUrl(string baseUrl) => (baseUrl ?? "").Trim().TrimEnd('/');

        private static string EnsureVendorVersionPath(string baseUrl, string hostSuffix, string version)
        {
            var value = TrimBaseUrl(baseUrl);
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !string.IsNullOrWhiteSpace(uri.AbsolutePath.Trim('/')) ||
                !uri.Host.EndsWith(hostSuffix, StringComparison.OrdinalIgnoreCase)) return value;
            return value + "/" + version;
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response)
        {
            if (!response.IsSuccessStatusCode) throw await CreateApiExceptionAsync(response).ConfigureAwait(false);
        }

        private static async Task<string> ReadStreamingResponseAsync(
            HttpResponseMessage response,
            Action<string> onDelta,
            Func<string, string> deltaParser,
            Func<string, string> completeParser,
            CancellationToken cancellationToken)
        {
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!mediaType.Contains("event-stream"))
            {
                var body = await ReadContentAsync(response.Content, MaxResponseCharacters, cancellationToken).ConfigureAwait(false);
                var content = completeParser(body);
                if (!string.IsNullOrEmpty(content)) onDelta?.Invoke(content);
                return content;
            }

            var result = new StringBuilder();
            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break;

                    if (line.Length > MaxSseLineCharacters)
                        throw new InvalidOperationException("流式响应单行数据过大，已中止读取。");
                    if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
                    var data = line.Substring(5).Trim();
                    if (data == "[DONE]") break;
                    var delta = deltaParser(data);
                    if (string.IsNullOrEmpty(delta)) continue;
                    result.Append(delta);
                    if (result.Length > MaxResponseCharacters)
                        throw new InvalidOperationException("响应内容过大，已中止读取。");
                    onDelta?.Invoke(delta);
                }
            }
            return result.ToString();
        }

        private static string ExtractOpenAiDelta(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                return (string)root.SelectToken("choices[0].delta.content")
                    ?? (string)root.SelectToken("choices[0].delta.reasoning_content")
                    ?? (string)root.SelectToken("choices[0].text")
                    ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractOpenAiContent(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                return (string)root.SelectToken("choices[0].message.content")
                    ?? (string)root.SelectToken("choices[0].message.reasoning_content")
                    ?? (string)root.SelectToken("choices[0].text")
                    ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractAnthropicDelta(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                return (string)root.SelectToken("delta.text") ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractAnthropicContent(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                return (string)root.SelectToken("content[0].text") ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string ExtractGeminiContent(string json)
        {
            try
            {
                var root = JObject.Parse(json);
                return (string)root.SelectToken("candidates[0].content.parts[0].text") ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static async Task<Exception> CreateApiExceptionAsync(HttpResponseMessage response)
        {
            var body = await ReadContentAsync(response.Content, MaxErrorCharacters).ConfigureAwait(false);
            string detail = null;
            try
            {
                var root = JObject.Parse(body);
                detail = (string)root.SelectToken("error.message") ?? (string)root.SelectToken("error.error.message") ?? (string)root["message"];
            }
            catch { }
            if (string.IsNullOrWhiteSpace(detail)) detail = body;
            if (detail?.Length > 600) detail = detail.Substring(0, 600);
            return new HttpRequestException($"API 请求失败 ({(int)response.StatusCode} {response.ReasonPhrase})：{detail}");
        }

        private static bool IsLocalEndpoint(Uri uri)
        {
            return uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string> ReadContentAsync(HttpContent content, int maxCharacters, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (content == null) return string.Empty;
            using (var stream = await content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var reader = new StreamReader(stream, Encoding.UTF8, true))
            {
                var builder = new StringBuilder();
                var buffer = new char[8192];
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                    if (count == 0) break;
                    if (builder.Length + count > maxCharacters)
                        throw new InvalidOperationException("响应内容过大，已中止读取。");
                    builder.Append(buffer, 0, count);
                }
                return builder.ToString();
            }
        }

        public void Dispose() => _httpClient.Dispose();
    }
}
