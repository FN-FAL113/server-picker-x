using ServerPickerX.Models;
using ServerPickerX.Services.DependencyInjection;
using ServerPickerX.Services.Loggers;
using ServerPickerX.Services.MessageBoxes;
using ServerPickerX.Services.Servers;
using ServerPickerX.Services.Settings;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace ServerPickerX.Settings
{
    // Publishing an app with trimmed assemblies or using AOT compilation for reduced build size
    // can break serialization due to limitations when using Reflection which analyzes dynamic types on runtime.
    // JsonSerializerContext preserves the types and provides serialization metadata on compile-time.
    [JsonSerializable(typeof(JsonSetting))]
    internal partial class SourceGenerationContext : JsonSerializerContext { }

    public class JsonSetting : ISetting
    {
        // Properties are virtual for unit test mocking 
        public virtual string warning { get; private set; } = "Do not modify settings here! only do it from the app!";

        public virtual string game_mode { set; get; } = "Counter Strike 2";

        public virtual string render_mode { set; get; } = "Software (CPU)";

        public virtual string language { set; get; } = "English | en-us";

        public virtual Dictionary<string, string> server_revisions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public virtual bool is_clustered { get; set; } = false;

        public virtual bool version_check_on_startup { get; set; } = true;

        public virtual bool dark_mode { get; set; } = false;

        public virtual List<PresetModel> server_presets { get; set; } = [];

        public virtual Dictionary<string, string> last_selected_preset_names { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonIgnore]
        public readonly string jsonFilePath = Path.Combine(AppContext.BaseDirectory, "settings.json");

        [JsonIgnore]
        public readonly JsonSerializerOptions serializerOptions = new()
        {
            TypeInfoResolver = SourceGenerationContext.Default,
            WriteIndented = true,
            IncludeFields = true,
        };

        [JsonIgnore]
        private IMessageBoxService _messageBoxService { get; set; }
        [JsonIgnore]
        private ILoggerService _loggerService { get; set; }

        [JsonIgnore]
        private readonly SemaphoreSlim _saveLock = new(1, 1);

        public JsonSetting() {}

        public JsonSetting(
            IMessageBoxService messageBoxService,
            ILoggerService logger
            )
        {
            _messageBoxService = messageBoxService;
            _loggerService = logger;
        }

        #pragma warning disable IL2026
        // Reflection is partially used here and might not be trim-compatible
        // unless JsonSerializerIsReflectionEnabledByDefault is set to true in .csproj
        public async Task LoadSettingsAsync()
        {
            try
            {
                // create local json settings if not exists with serialized object properties
                if (!File.Exists(jsonFilePath))
                {
                    using FileStream newSettingsFile = File.Create(jsonFilePath);

                    await JsonSerializer.SerializeAsync(newSettingsFile, this);

                    return;
                }

                using FileStream settingsFile = File.OpenRead(jsonFilePath);

                JsonSetting localSettings = await JsonSerializer.DeserializeAsync<JsonSetting>(settingsFile, serializerOptions) ?? this;

                game_mode = localSettings.game_mode;
                render_mode = localSettings.render_mode;
                language = localSettings.language;
                server_revisions = localSettings.server_revisions != null
                    ? new Dictionary<string, string>(localSettings.server_revisions, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                is_clustered = localSettings.is_clustered;
                version_check_on_startup = localSettings.version_check_on_startup;
                dark_mode = localSettings.dark_mode;
                server_presets = localSettings.server_presets ?? [];
                last_selected_preset_names = localSettings.last_selected_preset_names != null
                    ? new Dictionary<string, string>(localSettings.last_selected_preset_names, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                await _loggerService.LogErrorAsync("An error has occured while loading json settings", ex.Message);

                await _messageBoxService.ShowMessageBoxAsync("Error", "An error has occured while loading json settings");
            }
        }

        // Reflection is partially used here and might not be trim-compatible
        // unless JsonSerializerIsReflectionEnabledByDefault is set to true in .csproj
        public virtual async Task<bool> SaveSettingsAsync()
        {
            // Saves that start while another one is still writing would fail to open the file, so they wait their turn
            await _saveLock.WaitAsync();

            try
            {
                // Serialize before the first write await, asynchronous serialization continues on another thread
                // while the window keeps changing the same presets and fails with "Collection was modified"
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(this, serializerOptions);

                // Replaces the whole file, so no leftover characters from a longer previous version remain
                await File.WriteAllBytesAsync(jsonFilePath, json);

                return true;
            }
            catch (Exception ex)
            {
                await _loggerService.LogErrorAsync("An error has occured while saving json settings", ex.Message);

                await _messageBoxService.ShowMessageBoxAsync("Error", "An error has occured while saving json settings");

                return false;
            }
            finally
            {
                _saveLock.Release();
            }
        }

        public async Task<string> GetRevisionByGameModeAsync()
        {
            try
            {
                string appId = GetCurrentAppId();

                return server_revisions.TryGetValue(appId, out string? revision)
                    ? revision
                    : "-1";
            } catch (InvalidOperationException ex) {
                await _loggerService.LogErrorAsync("An error has occured while getting server revision by current game mode", ex.Message);

                throw;
            }
        }

        public async Task SetRevisionByGameModeAsync(string revision)
        {
            try
            {
                string appId = GetCurrentAppId();
                server_revisions[appId] = revision;

                await this.SaveSettingsAsync();
            }
            catch (InvalidOperationException ex)
            {
                await _loggerService.LogErrorAsync("An error has occured while setting server revision by current game mode", ex.Message);

                throw;
            }
        }

        private string GetCurrentAppId()
        {
            ServerDefinitionProvider serverDefinitionProvider =
                ServiceLocator.GetRequiredService<ServerDefinitionProvider>();

            return serverDefinitionProvider.GetAppIdByGameMode(this.game_mode);
        }

        public async Task SetGameModeAsync(string gameMode)
        {
            this.game_mode = gameMode;

            await this.SaveSettingsAsync();
        }

        public async Task SetRenderModeAsync(string renderMode)
        {
            this.render_mode = renderMode;

            await this.SaveSettingsAsync();
        }

        public async Task SetLanguageAsync(string language)
        {
            this.language = language;

            await this.SaveSettingsAsync();
        }

        public string GetLastSelectedPresetNameByGameMode()
        {
            if (string.IsNullOrWhiteSpace(game_mode))
            {
                return string.Empty;
            }

            return last_selected_preset_names.TryGetValue(game_mode, out string? presetName)
                ? presetName
                : string.Empty;
        }

        public async Task SetLastSelectedPresetNameByGameModeAsync(string presetName)
        {
            if (string.IsNullOrWhiteSpace(game_mode))
            {
                return;
            }

            last_selected_preset_names[game_mode] = presetName;

            await SaveSettingsAsync();
        }

        public async Task ClearLastSelectedPresetNameByGameModeAsync()
        {
            if (string.IsNullOrWhiteSpace(game_mode))
            {
                return;
            }

            last_selected_preset_names.Remove(game_mode);

            await SaveSettingsAsync();
        }

        public List<PresetModel> GetPresetsByGameMode(string gameMode)
        {
            string normalizedGameMode = gameMode ?? string.Empty;

            return (server_presets ?? [])
                .Where(preset => (preset.GameMode ?? string.Empty).Equals(normalizedGameMode, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        public PresetModel? GetPresetByGameMode(string gameMode, string presetName)
        {
            string normalizedGameMode = gameMode ?? string.Empty;
            string normalizedPresetName = presetName ?? string.Empty;

            return (server_presets ?? []).FirstOrDefault(preset =>
                (preset.GameMode ?? string.Empty).Equals(normalizedGameMode, StringComparison.OrdinalIgnoreCase) &&
                (preset.Name ?? string.Empty).Equals(normalizedPresetName, StringComparison.OrdinalIgnoreCase));
        }

        public bool HasDuplicatePresetNameByCurrentGameMode(string presetName)
        {
            string normalizedPresetName = presetName ?? string.Empty;

            return (server_presets ?? [])
                .Count(preset =>
                    (preset.GameMode ?? string.Empty).Equals(this.game_mode, StringComparison.OrdinalIgnoreCase) &&
                    (preset.Name ?? string.Empty).Equals(normalizedPresetName, StringComparison.OrdinalIgnoreCase)
                ) > 1;
        }

        public async Task AddOrUpdatePresetAsync(PresetModel preset)
        {
            server_presets ??= [];

            PresetModel? existingPreset = GetPresetByGameMode(preset.GameMode, preset.Name);

            List<string> blockedServerKeys = preset.BlockedServerKeys
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (existingPreset == null)
            {
                server_presets.Add(new PresetModel
                {
                    Name = preset.Name,
                    GameMode = preset.GameMode,
                    IsClustered = preset.IsClustered,
                    BlockedServerKeys = blockedServerKeys,
                });
            }
            else
            {
                existingPreset.IsClustered = preset.IsClustered;
                existingPreset.BlockedServerKeys = blockedServerKeys;
            }

            await SaveSettingsAsync();
        }

        public async Task RemovePresetAsync(string gameMode, string presetName)
        {
            server_presets ??= [];
            server_presets.RemoveAll(preset =>
                preset.GameMode.Equals(gameMode, StringComparison.OrdinalIgnoreCase) &&
                preset.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase));

            await SaveSettingsAsync();
        }

        public async Task<bool> PrunePresetEntriesByGameModeAsync(
            string gameMode,
            HashSet<string> clusteredServerKeys,
            HashSet<string> unclusteredServerKeys
            )
        {
            if (string.IsNullOrWhiteSpace(gameMode))
            {
                return false;
            }

            server_presets ??= [];

            bool presetsChanged = false;

            foreach (PresetModel preset in server_presets.Where(preset =>
                         (preset.GameMode ?? string.Empty).Equals(gameMode, StringComparison.OrdinalIgnoreCase)))
            {
                HashSet<string> validServerKeys = preset.IsClustered
                    ? clusteredServerKeys
                    : unclusteredServerKeys;

                List<string> prunedServerKeys = (preset.BlockedServerKeys ?? [])
                    .Where(serverKey => !string.IsNullOrWhiteSpace(serverKey) && validServerKeys.Contains(serverKey))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(serverKey => serverKey, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                List<string> currentServerKeys = (preset.BlockedServerKeys ?? [])
                    .Where(serverKey => !string.IsNullOrWhiteSpace(serverKey))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(serverKey => serverKey, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (currentServerKeys.SequenceEqual(prunedServerKeys, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                preset.BlockedServerKeys = prunedServerKeys;
                presetsChanged = true;
            }

            if (!presetsChanged)
            {
                return false;
            }

            await SaveSettingsAsync();

            return true;
        }


    }
}
