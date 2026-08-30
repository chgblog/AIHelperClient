using System;
using System.Collections.Generic;

namespace AIHelper.Models
{
    public class AiCompletionResult
    {
        public string Content { get; set; } = string.Empty;
        public int? PromptTokens { get; set; }
        public int? CompletionTokens { get; set; }
        public int? TotalTokens { get; set; }
        public TimeSpan FirstTokenDuration { get; set; }
        public TimeSpan TotalDuration { get; set; }
        public double TokensPerSecond { get; set; }

        public string FormatPerformanceStats()
        {
            // 1. 首字延迟XX毫秒（超过1秒则显示XX秒XX毫秒）
            string firstTokenStr;
            long firstTokenMs = Math.Max(0, (long)FirstTokenDuration.TotalMilliseconds);
            if (firstTokenMs < 1000)
            {
                firstTokenStr = $"首字延迟{firstTokenMs}毫秒";
            }
            else
            {
                long sec = firstTokenMs / 1000;
                long remMs = firstTokenMs % 1000;
                firstTokenStr = $"首字延迟{sec}秒{remMs}毫秒";
            }

            // 2. 每秒XX tokens
            string tpsStr = $"每秒{TokensPerSecond:0.#} tokens";

            // 3. 总耗时XX秒（超过1分则显示X分X秒）
            string totalTimeStr;
            double totalSec = Math.Max(0, TotalDuration.TotalSeconds);
            if (totalSec < 60)
            {
                totalTimeStr = $"总耗时{totalSec:0.#}秒";
            }
            else
            {
                int min = (int)TotalDuration.TotalMinutes;
                int remSec = TotalDuration.Seconds;
                totalTimeStr = $"总耗时{min}分{remSec}秒";
            }

            // 4. 总消耗XX tokens（如果无法获取则不显示该项）
            var parts = new List<string> { firstTokenStr, tpsStr, totalTimeStr };
            if (TotalTokens.HasValue && TotalTokens.Value > 0)
            {
                parts.Add($"总消耗{TotalTokens.Value} tokens");
            }

            return string.Join("，", parts);
        }
    }
}
