using System;
using System.Collections.Generic;
using System.Linq;

namespace AIHelper.Models
{
    public class AppSettings
    {
        public List<AiProvider> Providers { get; set; } = new List<AiProvider>();
        public string ActiveProviderId { get; set; }
        public List<ActionItem> Actions { get; set; } = new List<ActionItem>();

        public string PanelHotkeyModifiers { get; set; } = "Ctrl+Alt";
        public string PanelHotkeyKey { get; set; } = "Space";
        public string MainWindowHotkeyModifiers { get; set; } = "Shift";
        public string MainWindowHotkeyKey { get; set; } = "Space";
        public bool IsFirstRun { get; set; } = true;
        public bool ShowMainWindowOnStartup { get; set; } = true;
        public bool AutoStart { get; set; }
        public string ProxyServer { get; set; } = "";
        public double WindowWidth { get; set; } = 760;
        public double WindowHeight { get; set; } = 820;

        public bool EnableSelectionToolbar { get; set; } = true;
        /// <summary>
        /// 划词工具条是否增加复制按钮 (0: 不开启 [默认], 1: 开启且在第一个, 2: 开启且在最后一个)
        /// </summary>
        public int SelectionToolbarCopyMode { get; set; } = 0;
        public int SelectionAppScopeMode { get; set; }
        public string SelectionAppScopeApps { get; set; } = "";
        public int SelectionToolbarAutoHideSeconds { get; set; } = 3;

        public AiProvider GetActiveProvider()
        {
            return Providers?.FirstOrDefault(p => p.Id == ActiveProviderId)
                ?? Providers?.FirstOrDefault(p => p.IsActive)
                ?? Providers?.FirstOrDefault();
        }

        public static AppSettings CreateDefault()
        {
            var providerId = Guid.NewGuid().ToString();
            return new AppSettings
            {
                ActiveProviderId = providerId,
                Providers = new List<AiProvider>
                {
                    new AiProvider
                    {
                        Id = providerId,
                        Name = "OpenAI",
                        BaseUrl = "https://api.openai.com/v1",
                        Model = "gpt-4o-mini",
                        IsActive = true
                    }
                },
                Actions = CreateDefaultActions()
            };
        }

        public static List<ActionItem> CreateDefaultActions()
        {
            return new List<ActionItem>
            {
                new ActionItem { Name = "翻译", Prompt = "请将以下内容翻译为简体中文，只输出译文：\n\n{content}", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "T", IsBuiltIn = true, SortOrder = 1, Icon = "译" },
                new ActionItem { Name = "解释", Prompt = "请清晰、准确地解释以下内容：\n\n{content}", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "E", IsBuiltIn = true, SortOrder = 2, Icon = "释" },
                new ActionItem { Name = "摘要", Prompt = "请提炼以下内容的要点并给出简洁摘要：\n\n{content}", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "S", IsBuiltIn = true, SortOrder = 3, Icon = "摘" },
                new ActionItem { Name = "润色", Prompt = "请润色以下内容，使表达自然、专业，并只输出润色结果：\n\n{content}", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "R", IsBuiltIn = true, SortOrder = 4, Icon = "润" },
                new ActionItem { Name = "语法检查", Prompt = "请检查以下内容的语法和措辞问题，并给出修改建议：\n\n{content}", HotkeyModifiers = "Ctrl+Alt", HotkeyKey = "G", IsBuiltIn = true, SortOrder = 5, Icon = "检" }
            };
        }
    }
}
