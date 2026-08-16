using System;

namespace AIHelper.Models
{
    public static class AiProviderProtocols
    {
        public const string OpenAi = "OpenAI";
        public const string Anthropic = "Anthropic";
        public const string Gemini = "Gemini";

        public static string Normalize(string protocol)
        {
            if (string.Equals(protocol, Anthropic, StringComparison.OrdinalIgnoreCase)) return Anthropic;
            if (string.Equals(protocol, Gemini, StringComparison.OrdinalIgnoreCase)) return Gemini;
            return OpenAi;
        }

        public static string GetDefaultBaseUrl(string protocol)
        {
            switch (Normalize(protocol))
            {
                case Anthropic:
                    return "https://api.anthropic.com/v1";
                case Gemini:
                    return "https://generativelanguage.googleapis.com/v1beta";
                default:
                    return "https://api.openai.com/v1";
            }
        }
    }
}
