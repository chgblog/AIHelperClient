using System;
using System.Security.Cryptography;
using System.Text;

namespace AIHelper.Services
{
    public static class SecretProtectionService
    {
        public const string CurrentPrefix = "dpapi:v1:";

        private const string PreviousPrefix = "dpapi:";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AIHelper.Client.ProviderKey.v1");

        public static string Protect(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";

            var bytes = Encoding.UTF8.GetBytes(value);
            var protectedBytes = ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser);
            return CurrentPrefix + Convert.ToBase64String(protectedBytes);
        }

        public static string Unprotect(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!value.StartsWith(PreviousPrefix, StringComparison.Ordinal)) return value;

            var encoded = value.StartsWith(CurrentPrefix, StringComparison.Ordinal)
                ? value.Substring(CurrentPrefix.Length)
                : value.Substring(PreviousPrefix.Length);
            try
            {
                var protectedBytes = Convert.FromBase64String(encoded);
                if (protectedBytes.Length == 0) throw new FormatException();
                var bytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is CryptographicException)
            {
                throw new CryptographicException("保存的 API Key 无法解密。", ex);
            }
        }
    }
}
