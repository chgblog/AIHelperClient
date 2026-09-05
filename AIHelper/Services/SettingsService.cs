// Copyright (C) 2026 chgblog
// SPDX-License-Identifier: GPL-3.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AIHelper.Models;
using Newtonsoft.Json;

namespace AIHelper.Services
{
    public sealed class SettingsService
    {
        private static readonly Lazy<SettingsService> LazyInstance =
            new Lazy<SettingsService>(() => new SettingsService());
        private readonly string _settingsFilePath;

        public static SettingsService Instance => LazyInstance.Value;

        private SettingsService()
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AIHelper.Client");
            Directory.CreateDirectory(directory);
            _settingsFilePath = Path.Combine(directory, "settings.json");
        }

        public string SettingsFilePath => _settingsFilePath;
        public string GetSettingsDirectory() => Path.GetDirectoryName(_settingsFilePath);

        public AppSettings Load()
        {
            AppSettings settings = null;
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    settings = JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(_settingsFilePath));
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to load settings", ex);
                BackupBrokenSettings();
            }

            if (settings == null)
            {
                settings = TryLoadLegacySettings() ?? AppSettings.CreateDefault();
            }
            settings = Normalize(settings);
            return settings;
        }

        public void Save(AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings = Normalize(settings);
            var tempPath = _settingsFilePath + ".tmp";
            File.WriteAllText(tempPath, JsonConvert.SerializeObject(settings, Formatting.Indented));
            if (File.Exists(_settingsFilePath))
            {
                File.Replace(tempPath, _settingsFilePath, _settingsFilePath + ".bak", true);
            }
            else
            {
                File.Move(tempPath, _settingsFilePath);
            }
        }

        private static AppSettings Normalize(AppSettings settings)
        {
            if (settings.Providers == null || settings.Providers.Count == 0)
            {
                var defaults = AppSettings.CreateDefault();
                settings.Providers = defaults.Providers;
                settings.ActiveProviderId = defaults.ActiveProviderId;
            }

            foreach (var provider in settings.Providers)
            {
                if (string.IsNullOrWhiteSpace(provider.Id)) provider.Id = Guid.NewGuid().ToString();
                provider.Protocol = AiProviderProtocols.Normalize(provider.Protocol);
                if (string.IsNullOrWhiteSpace(provider.BaseUrl))
                {
                    provider.BaseUrl = AiProviderProtocols.GetDefaultBaseUrl(provider.Protocol);
                }
                if (provider.CustomHeaders == null)
                {
                    provider.CustomHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                var normalizedModels = new List<AiModel>();
                if (provider.Models != null)
                {
                    foreach (var model in provider.Models)
                    {
                        if (model == null || string.IsNullOrWhiteSpace(model.Id)) continue;
                        if (normalizedModels.Any(existing => string.Equals(existing.Id, model.Id, StringComparison.OrdinalIgnoreCase))) continue;
                        normalizedModels.Add(new AiModel
                        {
                            Id = model.Id.Trim(),
                            Name = string.IsNullOrWhiteSpace(model.Name) ? model.Id.Trim() : model.Name.Trim(),
                            Protocol = provider.Protocol
                        });
                    }
                }

                // Migrate the original single-model field into the new list without changing it.
                if (!string.IsNullOrWhiteSpace(provider.Model) &&
                    !normalizedModels.Any(model => string.Equals(model.Id, provider.Model.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    normalizedModels.Insert(0, new AiModel
                    {
                        Id = provider.Model.Trim(),
                        Name = provider.Model.Trim(),
                        Protocol = provider.Protocol
                    });
                }
                provider.Models = normalizedModels;
                if (string.IsNullOrWhiteSpace(provider.Model) && normalizedModels.Count > 0)
                {
                    provider.Model = normalizedModels[0].Id;
                }
            }

            var active = settings.GetActiveProvider() ?? settings.Providers[0];
            settings.ActiveProviderId = active.Id;
            foreach (var provider in settings.Providers) provider.IsActive = provider.Id == active.Id;

            if (settings.Actions == null || settings.Actions.Count == 0)
            {
                settings.Actions = AppSettings.CreateDefaultActions();
            }
            settings.Actions = settings.Actions.OrderBy(a => a.SortOrder).ToList();
            for (var i = 0; i < settings.Actions.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(settings.Actions[i].Id)) settings.Actions[i].Id = Guid.NewGuid().ToString();
                settings.Actions[i].SortOrder = i + 1;
            }

            if (settings.MainWindowHotkeyModifiers == null) settings.MainWindowHotkeyModifiers = "Shift";
            if (settings.MainWindowHotkeyKey == null) settings.MainWindowHotkeyKey = "Space";
            if (settings.PanelHotkeyModifiers == null) settings.PanelHotkeyModifiers = "Ctrl+Alt";
            if (settings.PanelHotkeyKey == null) settings.PanelHotkeyKey = "Space";
            if (settings.WindowWidth < 560) settings.WindowWidth = 760;
            if (settings.WindowHeight < 560) settings.WindowHeight = 820;
            if (settings.SelectionToolbarAutoHideSeconds < 1) settings.SelectionToolbarAutoHideSeconds = 4;
            if (!string.IsNullOrWhiteSpace(settings.ProxyServer) &&
                (!Uri.TryCreate(settings.ProxyServer.Trim(), UriKind.Absolute, out var proxyUri) ||
                 (proxyUri.Scheme != Uri.UriSchemeHttp && proxyUri.Scheme != Uri.UriSchemeHttps) ||
                 !string.IsNullOrEmpty(proxyUri.UserInfo)))
            {
                settings.ProxyServer = "";
            }
            return settings;
        }

        private void BackupBrokenSettings()
        {
            try
            {
                if (File.Exists(_settingsFilePath))
                {
                    File.Copy(_settingsFilePath, _settingsFilePath + ".invalid", true);
                }
            }
            catch { }
        }

        private static AppSettings TryLoadLegacySettings()
        {
            try
            {
                var legacyPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "AIHelper", "settings.json");
                if (!File.Exists(legacyPath)) return null;
                var legacy = JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(legacyPath));
                if (legacy == null) return null;

                // The old project stored actions and global settings under the same names.
                // Keep those values, but force provider setup because old web platforms are not API providers.
                legacy.Providers = null;
                legacy.ActiveProviderId = null;
                legacy.IsFirstRun = true;
                return legacy;
            }
            catch (Exception ex)
            {
                Logger.LogError("Failed to migrate legacy settings", ex);
                return null;
            }
        }
    }
}
