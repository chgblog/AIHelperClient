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
                UnprotectRejectsInvalidProtectedValue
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
                throw new InvalidOperationException(name + " mismatch");
        }
    }
}
