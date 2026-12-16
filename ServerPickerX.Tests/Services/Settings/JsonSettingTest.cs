using Moq;
using ServerPickerX.Models;
using ServerPickerX.Services.Loggers;
using ServerPickerX.Services.MessageBoxes;
using ServerPickerX.Settings;
using System.Text.Json;

namespace ServerPickerX.Tests.Services.Settings
{
    public class JsonSettingTest : IDisposable
    {
        private const string SettingsFilePath = "./settings.json";

        private readonly JsonSetting _jsonSetting;

        public JsonSettingTest()
        {
            File.Delete(SettingsFilePath);

            _jsonSetting = new JsonSetting(
                new Mock<IMessageBoxService>().Object,
                new Mock<ILoggerService>().Object
                );
        }

        public void Dispose()
        {
            File.Delete(SettingsFilePath);
        }

        [Fact]
        public async Task Test_SaveSettings_OverlappingSavesKeepTheLastState()
        {
            // Arrange
            AddManyPresets();

            List<Task<bool>> saves = [];

            // Act
            // Ticking several servers quickly starts a save per tick before the previous one finished
            for (int i = 0; i < 20; i++)
            {
                _jsonSetting.language = $"Language {i}";
                saves.Add(_jsonSetting.SaveSettingsAsync());
            }

            bool[] results = await Task.WhenAll(saves);

            // Assert
            Assert.All(results, Assert.True);

            using JsonDocument saved = JsonDocument.Parse(await File.ReadAllTextAsync(SettingsFilePath));

            Assert.Equal("Language 19", saved.RootElement.GetProperty("language").GetString());
        }

        [Fact]
        public async Task Test_SaveSettings_ChangesWhileSavingDoNotFailTheSave()
        {
            // Arrange
            AddManyPresets();

            // Act
            Task<bool> save = _jsonSetting.SaveSettingsAsync();

            // The window keeps editing presets while an earlier save is still writing the file
            for (int i = 0; !save.IsCompleted; i++)
            {
                _jsonSetting.last_selected_preset_names[$"Game {i}"] = $"Preset {i}";
                _jsonSetting.last_selected_preset_names.Remove($"Game {i - 1}");
                _jsonSetting.server_presets[i % 200].BlockedServerKeys.Add($"server_{i}");
                _jsonSetting.server_presets[i % 200].BlockedServerKeys.RemoveAt(0);
            }

            // Assert
            Assert.True(await save);
        }

        // A settings file with many presets is written in several chunks, so a save is still running when the next starts
        private void AddManyPresets()
        {
            for (int i = 0; i < 200; i++)
            {
                _jsonSetting.server_presets.Add(new PresetModel
                {
                    Name = $"Preset {i}",
                    GameMode = "Counter Strike 2",
                    BlockedServerKeys = Enumerable.Range(0, 50).Select(key => $"server_{key}").ToList(),
                });
            }
        }
    }
}
