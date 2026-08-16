# AIHelper Client

这是基于原 `AIHelper_Web` 重构的纯 WPF Windows 客户端。客户端不嵌入 WebView2，也不依赖网页 DOM 注入；它通过配置的 OpenAI 兼容接口直接请求模型，并在 WPF 主窗口中显示流式结果。

## 功能

- 提供商管理：名称、协议、`Base URL`、API Key 和多个模型，可设置当前提供商并测试连接。
- 兼容 OpenAI Chat Completions 协议的服务，包括 OpenAI、OpenRouter、DeepSeek、Ollama 等兼容接口。
- 支持 Anthropic 和 Gemini 协议；在提供商编辑窗口中可按协议获取远端模型列表、批量添加模型并恢复已保存的模型选择。
- 原生多轮会话、流式输出、停止请求、新会话和剪贴板复制。
- 自定义提示词动作、动作排序和每个动作的全局快捷键。
- 选中文字后弹出悬浮工具条，直接执行任意自定义动作。
- 系统托盘、开机启动、动作面板快捷键、代理和划词应用范围设置。
- 配置保存到 `%APPDATA%\AIHelper.Client\settings.json`；API Key 使用 Windows 当前用户 DPAPI 加密保存。

## 提供商配置

`Base URL` 填写服务的 API 根地址，例如 `https://api.openai.com/v1`。OpenAI 兼容协议会自动请求 `${Base URL}/chat/completions`，Anthropic 会请求 `/messages` 和 `/models`，Gemini 会请求 `/models` 和对应模型的 `:streamGenerateContent`；也可以直接填写兼容服务提供的完整资源端点。模型可通过“获取模型列表”选择，API Key 可留空用于 OpenAI 兼容的本地或无需鉴权服务。

## 构建

要求 Windows 10/11、.NET Framework 4.8 Developer Pack 和 Visual Studio 的 WPF/.NET 桌面开发工作负载：

```text
打开 AIHelper_Client.sln
选择 x64 / Release
构建解决方案
```

输出程序为 `AIHelper/bin/x64/Release/net48/AIHelper.Client.exe`。原 Web 版本仍保留在同级 `AIHelper_Web` 目录，两个项目互不覆盖配置和单实例锁。
