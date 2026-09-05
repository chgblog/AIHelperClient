using System;
using System.Security.Cryptography;
using AIHelper.Models;
using AIHelper.Services;
using Newtonsoft.Json;

namespace AIHelper.Tests
{
    public class SecretProtectionTests
    {
        public static int Main()
        {
            var tests = new Action[]
            {
                ProtectProducesVersionedCiphertextWithoutPlaintext,
                ProviderJsonRoundTripsApiKeyWithoutPersistingPlaintext,
                UnprotectAcceptsLegacyPlaintextAndPreviousDpapiPrefix,
                UnprotectRejectsInvalidProtectedValue,
                FormatPerformanceStats_UnderThresholds_FormatsCorrectly,
                FormatPerformanceStats_OverThresholds_FormatsCorrectly,
                FormatPerformanceStats_WithoutTotalTokens_OmitsTotalTokensItem,
                ExtractOpenAiUsage_ExtractsTokensCorrectly,
                ExtractAnthropicUsage_ExtractsTokensCorrectly,
                ExtractGeminiUsage_ExtractsTokensCorrectly,
                ExtractResponsesUsage_ExtractsTokensCorrectly,
                ExtractResponsesDelta_ExtractsDeltaCorrectly,
                ExtractResponsesContent_ExtractsOutputMessageCorrectly,
                Normalize_ResponsesProtocol_NormalizesCorrectly,
                EstimateTokenCount_ProducesValidEstimates,
                AreHotkeysEqual_SameModifiersDifferentOrder_ReturnsTrue,
                FormatHotkey_FormatsKeyNameAndModifiersCorrectly,
                CheckInternalConflict_DetectsPanelConflict,
                CheckInternalConflict_DetectsMainWindowConflict,
                CheckInternalConflict_DetectsActionConflict
            };
            var failures = 0;
            foreach (var test in tests)
            {
                try
                {
                    test();
                    Console.WriteLine("PASS " + test.Method.Name);
                }
                catch (Exception ex)
                {
                    failures++;
                    Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + ex.Message);
                }
            }
            return failures;
        }

        private static void ProtectProducesVersionedCiphertextWithoutPlaintext()
        {
            const string secret = "sk-live-test-key-123";

            var protectedValue = SecretProtectionService.Protect(secret);

            AssertTrue(protectedValue.StartsWith("dpapi:v1:", StringComparison.Ordinal), "ciphertext prefix");
            AssertFalse(protectedValue.Contains(secret), "ciphertext contains plaintext");
            AssertEqual(secret, SecretProtectionService.Unprotect(protectedValue), "round trip");
        }

        private static void ProviderJsonRoundTripsApiKeyWithoutPersistingPlaintext()
        {
            const string secret = "sk-live-provider-key";
            var provider = new AiProvider { Name = "Test", ApiKey = secret };

            var json = JsonConvert.SerializeObject(provider);
            var restored = JsonConvert.DeserializeObject<AiProvider>(json);

            AssertTrue(json.Contains("\"ApiKey\":\"dpapi:v1:"), "serialized ciphertext");
            AssertFalse(json.Contains(secret), "serialized plaintext");
            AssertEqual(secret, restored.ApiKey, "deserialized API key");
        }

        private static void UnprotectAcceptsLegacyPlaintextAndPreviousDpapiPrefix()
        {
            const string secret = "legacy-provider-key";
            var currentValue = SecretProtectionService.Protect(secret);
            var previousValue = "dpapi:" + currentValue.Substring("dpapi:v1:".Length);

            AssertEqual(secret, SecretProtectionService.Unprotect(secret), "legacy plaintext");
            AssertEqual(secret, SecretProtectionService.Unprotect(previousValue), "previous prefix");
        }

        private static void UnprotectRejectsInvalidProtectedValue()
        {
            try
            {
                SecretProtectionService.Unprotect("dpapi:v1:not-valid-base64");
            }
            catch (CryptographicException)
            {
                return;
            }
            throw new InvalidOperationException("invalid protected value was accepted");
        }

        private static void FormatPerformanceStats_UnderThresholds_FormatsCorrectly()
        {
            var result = new AiCompletionResult
            {
                FirstTokenDuration = TimeSpan.FromMilliseconds(450),
                TokensPerSecond = 35.2,
                TotalDuration = TimeSpan.FromSeconds(2.3),
                TotalTokens = 500
            };

            var stats = result.FormatPerformanceStats();
            AssertEqual("首字延迟450毫秒，每秒35.2 tokens，总耗时2.3秒，总消耗500 tokens", stats, "under thresholds stats");
        }

        private static void FormatPerformanceStats_OverThresholds_FormatsCorrectly()
        {
            var result = new AiCompletionResult
            {
                FirstTokenDuration = TimeSpan.FromMilliseconds(1250),
                TokensPerSecond = 20.0,
                TotalDuration = TimeSpan.FromSeconds(75),
                TotalTokens = 1200
            };

            var stats = result.FormatPerformanceStats();
            AssertEqual("首字延迟1秒250毫秒，每秒20 tokens，总耗时1分15秒，总消耗1200 tokens", stats, "over thresholds stats");
        }

        private static void FormatPerformanceStats_WithoutTotalTokens_OmitsTotalTokensItem()
        {
            var resultWithoutTokens = new AiCompletionResult
            {
                FirstTokenDuration = TimeSpan.FromMilliseconds(600),
                TokensPerSecond = 18.5,
                TotalDuration = TimeSpan.FromSeconds(3.8),
                TotalTokens = null
            };

            var statsWithout = resultWithoutTokens.FormatPerformanceStats();
            AssertEqual("首字延迟600毫秒，每秒18.5 tokens，总耗时3.8秒", statsWithout, "omits total tokens when null");

            var resultWithZero = new AiCompletionResult
            {
                FirstTokenDuration = TimeSpan.FromMilliseconds(600),
                TokensPerSecond = 18.5,
                TotalDuration = TimeSpan.FromSeconds(3.8),
                TotalTokens = 0
            };
            var statsWithZero = resultWithZero.FormatPerformanceStats();
            AssertEqual("首字延迟600毫秒，每秒18.5 tokens，总耗时3.8秒", statsWithZero, "omits total tokens when zero");
        }

        private static void ExtractOpenAiUsage_ExtractsTokensCorrectly()
        {
            const string json = "{\"id\":\"chatcmpl-1\",\"usage\":{\"prompt_tokens\":15,\"completion_tokens\":25,\"total_tokens\":40}}";
            var usage = new AiClientService.UsageAccumulator();
            AiClientService.ExtractOpenAiUsage(json, usage);

            AssertEqual("15", usage.PromptTokens?.ToString(), "OpenAI prompt tokens");
            AssertEqual("25", usage.CompletionTokens?.ToString(), "OpenAI completion tokens");
            AssertEqual("40", usage.TotalTokens?.ToString(), "OpenAI total tokens");
        }

        private static void ExtractAnthropicUsage_ExtractsTokensCorrectly()
        {
            const string msgStartJson = "{\"type\":\"message_start\",\"message\":{\"usage\":{\"input_tokens\":12,\"output_tokens\":1}}}";
            const string msgDeltaJson = "{\"type\":\"message_delta\",\"usage\":{\"output_tokens\":30}}";
            var usage = new AiClientService.UsageAccumulator();
            AiClientService.ExtractAnthropicUsage(msgStartJson, usage);
            AiClientService.ExtractAnthropicUsage(msgDeltaJson, usage);

            AssertEqual("12", usage.PromptTokens?.ToString(), "Anthropic prompt tokens");
            AssertEqual("30", usage.CompletionTokens?.ToString(), "Anthropic completion tokens");
            AssertEqual("42", usage.TotalTokens?.ToString(), "Anthropic total tokens");
        }

        private static void ExtractGeminiUsage_ExtractsTokensCorrectly()
        {
            const string json = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"hi\"}]}}],\"usageMetadata\":{\"promptTokenCount\":18,\"candidatesTokenCount\":22,\"totalTokenCount\":40}}";
            var usage = new AiClientService.UsageAccumulator();
            AiClientService.ExtractGeminiUsage(json, usage);

            AssertEqual("18", usage.PromptTokens?.ToString(), "Gemini prompt tokens");
            AssertEqual("22", usage.CompletionTokens?.ToString(), "Gemini completion tokens");
            AssertEqual("40", usage.TotalTokens?.ToString(), "Gemini total tokens");
        }

        private static void ExtractResponsesUsage_ExtractsTokensCorrectly()
        {
            // Test response.completed event format
            const string completedEventJson = "{\"type\":\"response.completed\",\"response\":{\"id\":\"resp-1\",\"usage\":{\"input_tokens\":14,\"output_tokens\":26,\"total_tokens\":40}}}";
            var usage1 = new AiClientService.UsageAccumulator();
            AiClientService.ExtractResponsesUsage(completedEventJson, usage1);
            AssertEqual("14", usage1.PromptTokens?.ToString(), "Responses completed input tokens");
            AssertEqual("26", usage1.CompletionTokens?.ToString(), "Responses completed output tokens");
            AssertEqual("40", usage1.TotalTokens?.ToString(), "Responses completed total tokens");

            // Test non-streaming direct usage format with prompt_tokens/completion_tokens fallback
            const string directUsageJson = "{\"id\":\"resp-2\",\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":20,\"total_tokens\":30}}";
            var usage2 = new AiClientService.UsageAccumulator();
            AiClientService.ExtractResponsesUsage(directUsageJson, usage2);
            AssertEqual("10", usage2.PromptTokens?.ToString(), "Responses direct prompt tokens");
            AssertEqual("20", usage2.CompletionTokens?.ToString(), "Responses direct completion tokens");
            AssertEqual("30", usage2.TotalTokens?.ToString(), "Responses direct total tokens");
        }

        private static void ExtractResponsesDelta_ExtractsDeltaCorrectly()
        {
            const string textDelta = "{\"type\":\"response.output_text.delta\",\"delta\":\"Hello\",\"item_id\":\"msg_1\"}";
            AssertEqual("Hello", AiClientService.ExtractResponsesDelta(textDelta), "output_text delta");

            const string reasoningDelta = "{\"type\":\"response.reasoning_text.delta\",\"delta\":\"Thinking...\",\"item_id\":\"rs_1\"}";
            AssertEqual("Thinking...", AiClientService.ExtractResponsesDelta(reasoningDelta), "reasoning_text delta");

            const string legacyDelta = "{\"type\":\"response.text.delta\",\"delta\":\"World\"}";
            AssertEqual("World", AiClientService.ExtractResponsesDelta(legacyDelta), "text delta");
        }

        private static void ExtractResponsesContent_ExtractsOutputMessageCorrectly()
        {
            const string json = "{\"id\":\"resp-1\",\"output\":[{\"type\":\"reasoning\",\"content\":[]},{\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"output_text\",\"text\":\"Response from model.\"}]}]}";
            AssertEqual("Response from model.", AiClientService.ExtractResponsesContent(json), "extracted output message text");
        }

        private static void Normalize_ResponsesProtocol_NormalizesCorrectly()
        {
            AssertEqual(AiProviderProtocols.Responses, AiProviderProtocols.Normalize("Responses"), "normalize Responses");
            AssertEqual(AiProviderProtocols.Responses, AiProviderProtocols.Normalize("responses"), "normalize lowercase responses");
            AssertEqual(AiProviderProtocols.Responses, AiProviderProtocols.Normalize("OpenAI Responses"), "normalize OpenAI Responses");
            AssertEqual(AiProviderProtocols.Responses, AiProviderProtocols.Normalize("OpenAI-Responses"), "normalize OpenAI-Responses");
            AssertEqual("https://api.openai.com/v1", AiProviderProtocols.GetDefaultBaseUrl(AiProviderProtocols.Responses), "Responses default BaseUrl");
        }

        private static void EstimateTokenCount_ProducesValidEstimates()
        {
            var cjkEstimate = AiClientService.EstimateTokenCount("你好世界，这是一个性能测试文本。");
            AssertTrue(cjkEstimate > 10, "CJK token estimate > 10");

            var engEstimate = AiClientService.EstimateTokenCount("Hello world, this is a performance test string.");
            AssertTrue(engEstimate > 5, "English token estimate > 5");
        }

        private static void AreHotkeysEqual_SameModifiersDifferentOrder_ReturnsTrue()
        {
            AssertTrue(HotkeyService.AreHotkeysEqual("Ctrl+Alt", "Space", "Alt+Ctrl", "Space"), "Ctrl+Alt == Alt+Ctrl");
            AssertTrue(HotkeyService.AreHotkeysEqual("Shift", "Space", "shift", "space"), "case insensitive");
            AssertFalse(HotkeyService.AreHotkeysEqual("Ctrl", "Space", "Alt", "Space"), "Ctrl != Alt");
            AssertFalse(HotkeyService.AreHotkeysEqual("Ctrl+Alt", "Space", "Ctrl+Alt", "A"), "Space != A");
        }

        private static void FormatHotkey_FormatsKeyNameAndModifiersCorrectly()
        {
            AssertEqual("Ctrl + Alt + Space", HotkeyService.FormatHotkey("Ctrl+Alt", "Space"), "format Ctrl+Alt+Space");
            AssertEqual("Shift + Space", HotkeyService.FormatHotkey("Shift", "Space"), "format Shift+Space");
            AssertEqual("Ctrl + 1", HotkeyService.FormatHotkey("Ctrl", "D1"), "format D1 -> 1");
            AssertEqual("未设置", HotkeyService.FormatHotkey("", ""), "format empty");
        }

        private static void CheckInternalConflict_DetectsPanelConflict()
        {
            var settings = new AppSettings
            {
                PanelHotkeyModifiers = "Ctrl+Alt",
                PanelHotkeyKey = "Space",
                MainWindowHotkeyModifiers = "Shift",
                MainWindowHotkeyKey = "Space"
            };

            var conflict = HotkeyService.CheckInternalConflict("Alt+Ctrl", "Space", "MainWindow", null, settings);
            AssertTrue(conflict.HasConflict, "panel conflict detected");
            AssertEqual(HotkeyConflictSource.Panel.ToString(), conflict.Source.ToString(), "panel conflict source");
        }

        private static void CheckInternalConflict_DetectsMainWindowConflict()
        {
            var settings = new AppSettings
            {
                PanelHotkeyModifiers = "Ctrl+Alt",
                PanelHotkeyKey = "Space",
                MainWindowHotkeyModifiers = "Shift",
                MainWindowHotkeyKey = "Space"
            };

            var conflict = HotkeyService.CheckInternalConflict("Shift", "Space", "Panel", null, settings);
            AssertTrue(conflict.HasConflict, "main window conflict detected");
            AssertEqual(HotkeyConflictSource.MainWindow.ToString(), conflict.Source.ToString(), "main window conflict source");
        }

        private static void CheckInternalConflict_DetectsActionConflict()
        {
            var settings = new AppSettings
            {
                PanelHotkeyModifiers = "Ctrl+Alt",
                PanelHotkeyKey = "Space",
                MainWindowHotkeyModifiers = "Shift",
                MainWindowHotkeyKey = "Space",
                Actions = new System.Collections.Generic.List<ActionItem>
                {
                    new ActionItem { Id = "act-1", Name = "翻译", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "T" }
                }
            };

            var conflict = HotkeyService.CheckInternalConflict("Ctrl+Alt", "T", "Panel", null, settings);
            AssertTrue(conflict.HasConflict, "action conflict detected");
            AssertEqual(HotkeyConflictSource.Action.ToString(), conflict.Source.ToString(), "action conflict source");

            // Excluded action itself should not conflict
            var selfCheck = HotkeyService.CheckInternalConflict("Ctrl+Alt", "T", "Action", "act-1", settings);
            AssertFalse(selfCheck.HasConflict, "exclude self action should not conflict");
        }

        private static void AssertTrue(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name + " was false");
        }

        private static void AssertFalse(bool condition, string name)
        {
            if (condition) throw new InvalidOperationException(name + " was true");
        }

        private static void AssertEqual(string expected, string actual, string name)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                throw new InvalidOperationException(name + " mismatch: expected [" + expected + "], got [" + actual + "]");
        }
    }
}
