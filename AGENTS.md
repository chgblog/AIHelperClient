# Repository Guidelines

## Project Structure & Module Organization

`AIHelper_Client.sln` contains the single `AIHelper/AIHelper.csproj` WPF application targeting .NET Framework 4.8. Organize changes by responsibility:

- `AIHelper/Models/`: configuration and domain models.
- `AIHelper/Services/`: API, persistence, hotkey, clipboard, logging, and integration services.
- `AIHelper/Views/`: WPF windows and controls (`.xaml` plus matching `.xaml.cs`).
- `AIHelper/App.xaml*`: application startup and global resources.
- `AIHelper/icon.ico`: packaged application resource.

Keep generated `AIHelper/bin/`, `AIHelper/obj/`, and `.vs/` files out of commits; they are already ignored.

## Build, Test, and Development Commands

Use Visual Studio 2022 on Windows with the .NET Framework 4.8 Developer Pack and WPF/.NET desktop workload installed. From a Developer PowerShell, build the solution with:

```powershell
dotnet build .\AIHelper_Client.sln -c Release
```

For interactive development, open the solution, select `Release` or `Debug`, and start the `AIHelper.Client` project. Release output is written beneath `AIHelper/bin/`.

## Coding Style & Naming Conventions

Follow the existing C# style: four-space indentation, braces on their own lines, nullable checks where needed, and concise expression-bodied members only for simple operations. Use PascalCase for types, methods, and public properties; camelCase for parameters and locals; and `_camelCase` for private fields. Match XAML names and code-behind class names. Keep UI logic in views and reusable or external-effect logic in `Services`.

## Testing Guidelines

No automated test project is currently included. Before submitting changes, build both Debug and Release configurations and manually exercise affected flows (provider connection, streaming, settings persistence, hotkeys, and selection toolbar as applicable). Add focused tests in a separate test project if introducing logic that can be isolated from WPF or Windows-only APIs.

## Commit & Pull Request Guidelines

Use short, imperative commit subjects such as `Fix provider endpoint resolution` or `Add settings validation`; keep unrelated changes separate. Pull requests should explain user-visible behavior, identify affected areas, describe manual verification, and include screenshots or recordings for UI changes. Call out configuration, API, or security implications, especially anything touching stored API keys or `%APPDATA%\AIHelper.Client\settings.json`.
