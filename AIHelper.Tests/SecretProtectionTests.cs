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
                EstimateTokenCount_ProducesValidEstimates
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

        private static void EstimateTokenCount_ProducesValidEstimates()
        {
            var cjkEstimate = AiClientService.EstimateTokenCount("你好世界，这是一个性能测试文本。");
            AssertTrue(cjkEstimate > 10, "CJK token estimate > 10");

            var engEstimate = AiClientService.EstimateTokenCount("Hello world, this is a performance test string.");
            AssertTrue(engEstimate > 5, "English token estimate > 5");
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
