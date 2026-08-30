# AIHelper Client

这是一款轻量高效的 Windows 桌面级 AI 效率工具。支持接入 OpenAI 等多平台模型，具备全局快捷键与划词悬浮工具栏。内置翻译、解释、摘要、润色与语法检查等预设动作，支持自定义 Prompt 与流式 Markdown 实时渲染，助您在任意应用中实现沉浸、无缝的 AI 交互体验。

<img width="760" height="820" alt="image" src="https://github.com/user-attachments/assets/7c5bb211-f851-4dee-a0c0-92b9f176959c" />

<img width="666" height="673" alt="image" src="https://github.com/user-attachments/assets/0d6cff10-7729-4b25-a0cd-49cf02fba558" />

<img width="415" height="79" alt="image" src="https://github.com/user-attachments/assets/e35356bd-21da-4c92-b24a-e42585ff583f" />

<img width="806" height="633" alt="image" src="https://github.com/user-attachments/assets/1d184e4b-43ab-4d19-81ae-90568f1df284" />

<img width="806" height="633" alt="image" src="https://github.com/user-attachments/assets/d058ec83-2dcc-4bb5-8e35-df8a97a711eb" />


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

# 也可通过命令：
dotnet build AIHelper/AIHelper.csproj -c Release
```

输出程序为 `AIHelper/bin/x64/Release/net48/AIHelper.Client.exe`。

## 验证下载文件由Github Action通过源码自动编译打包

- **校验文件哈希（Windows PowerShell）：**

```
Get-FileHash .\AIHelper.zip -Algorithm SHA256
```

- **验证 GitHub 官方构建存证**（使用 GitHub CLI）：

```
gh attestation verify AIHelper.zip --repo chgblog/AIHelperClient
```

## 🔗 友情链接 

- **[linux.do](https://linux.do)** - 没事儿就想去逛逛的社区

## 📄 许可协议

基于 [GNU 通用公共许可证 v3.0（GPL-3.0）](LICENSE) 发布。
