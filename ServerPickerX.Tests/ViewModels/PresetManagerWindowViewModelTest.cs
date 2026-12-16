using Moq;
using MsBox.Avalonia.Enums;
using ServerPickerX.Models;
using ServerPickerX.Services.Localizations;
using ServerPickerX.Services.Loggers;
using ServerPickerX.Services.MessageBoxes;
using ServerPickerX.Services.Pings;
using ServerPickerX.Services.Servers;
using ServerPickerX.Services.SystemFirewalls;
using ServerPickerX.Services.Themes;
using ServerPickerX.Settings;
using ServerPickerX.ViewModels;
using System.ComponentModel;
using System.Net;

namespace ServerPickerX.Tests.ViewModels
{
    public class PresetManagerWindowViewModelTest
    {
        private const string GameMode = "Counter Strike 2";
        private const string PresetName = "Mine";

        private readonly Mock<IMessageBoxService> _messageBoxService;
        private readonly Mock<ILocalizationService> _localizationService;
        private readonly Mock<IServerDataService> _serverDataService;
        private readonly Mock<JsonSetting> _jsonSetting;
        private readonly MainWindowViewModel _mainVm;
        private readonly PresetModel _preset;

        // This constructor acts as the setup function
        public PresetManagerWindowViewModelTest()
        {
            _messageBoxService = new Mock<IMessageBoxService>();
            _localizationService = new Mock<ILocalizationService>();
            _serverDataService = new Mock<IServerDataService>();

            // Real preset logic, only the file write is replaced
            _jsonSetting = new Mock<JsonSetting> { CallBase = true };
            _jsonSetting.Setup(i => i.SaveSettingsAsync()).ReturnsAsync(true);

            _localizationService
                .Setup(i => i.GetLocaleValue(It.IsAny<string>()))
                .Returns((string key) => key);

            _serverDataService.Setup(i => i.GetServerData()).Returns(new ServerData
            {
                UnclusteredServers = [CreateServer("d"), CreateServer("b"), CreateServer("a"), CreateServer("c")],
                ClusteredServers = [CreateServer("cluster", "Sweden"), CreateServer("cluster", "India")],
            });

            _preset = new PresetModel { Name = PresetName, GameMode = GameMode };

            JsonSetting setting = _jsonSetting.Object;
            setting.game_mode = GameMode;
            setting.server_presets = [_preset];

            var pingService = new Mock<IPingService>();

            pingService
                .Setup(i => i.SendPingAsync(It.IsAny<IPAddress>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(1L);

            _mainVm = new MainWindowViewModel(
                new Mock<ILoggerService>().Object,
                _messageBoxService.Object,
                _localizationService.Object,
                _serverDataService.Object,
                new Mock<ISystemFirewallService>().Object,
                pingService.Object,
                new Mock<IThemeService>().Object,
                setting
                );
        }

        [Fact]
        public async Task Test_SetAllServersBlocked_BlocksEveryServerWithOneSave()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetAllServersBlockedAsync(true);

            // Assert
            Assert.Equal(["a", "b", "c", "d"], _preset.BlockedServerKeys);
            _jsonSetting.Verify(i => i.SaveSettingsAsync(), Times.Once);
        }

        [Fact]
        public async Task Test_SetAllServersBlocked_UnblocksEveryServer()
        {
            // Arrange
            _preset.BlockedServerKeys = ["a", "b"];
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetAllServersBlockedAsync(false);

            // Assert
            Assert.Empty(_preset.BlockedServerKeys);
            Assert.All(vm.PresetServers, server => Assert.False(server.IsBlocked));
        }

        [Fact]
        public async Task Test_SetAllServersBlocked_ClusteredPresetStoresClusterNames()
        {
            // Arrange
            _preset.IsClustered = true;
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetAllServersBlockedAsync(true);

            // Assert
            Assert.Equal(["India", "Sweden"], _preset.BlockedServerKeys);
        }

        [Fact]
        public async Task Test_SetSelectedServersBlocked_ChangesOnlySelection()
        {
            // Arrange
            _preset.BlockedServerKeys = ["a"];
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetSelectedServersBlockedAsync([GetServer(vm, "b"), GetServer(vm, "c")], true);

            // Assert
            Assert.Equal(["a", "b", "c"], _preset.BlockedServerKeys);
            _jsonSetting.Verify(i => i.SaveSettingsAsync(), Times.Once);
        }

        [Fact]
        public async Task Test_SetSelectedServersBlocked_UnblocksOnlySelection()
        {
            // Arrange
            _preset.BlockedServerKeys = ["a", "b"];
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetSelectedServersBlockedAsync([GetServer(vm, "b")], false);

            // Assert
            Assert.Equal(["a"], _preset.BlockedServerKeys);
        }

        [Fact]
        public async Task Test_SetSelectedServersBlocked_ShowsMessageWhenNothingIsSelected()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();

            // Act
            await vm.SetSelectedServersBlockedAsync([], true);
            await vm.SetSelectedServersBlockedAsync([], false);

            // Assert
            _messageBoxService.Verify(i => i.ShowMessageBoxAsync(
                "MessageBoxInfoTitle", "SelectOneServerToBlockDialogue", It.IsAny<Icon>()), Times.Once);
            _messageBoxService.Verify(i => i.ShowMessageBoxAsync(
                "MessageBoxInfoTitle", "SelectOneServerToUnblockDialogue", It.IsAny<Icon>()), Times.Once);
            _jsonSetting.Verify(i => i.SaveSettingsAsync(), Times.Never);
        }

        [Fact]
        public async Task Test_SetClickedServerBlocked_InsideSelectionChangesEverySelectedServer()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();
            PresetServerModel clickedServer = GetServer(vm, "b");

            // The checkbox binding has already flipped the clicked box when the click handler runs
            clickedServer.IsBlocked = true;

            // Act
            await vm.SetClickedServerBlockedAsync(clickedServer, [clickedServer, GetServer(vm, "c")]);

            // Assert
            Assert.Equal(["b", "c"], _preset.BlockedServerKeys);
        }

        [Fact]
        public async Task Test_SetClickedServerBlocked_OutsideSelectionChangesOnlyThatServer()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();
            PresetServerModel clickedServer = GetServer(vm, "a");

            clickedServer.IsBlocked = true;

            // Act
            await vm.SetClickedServerBlockedAsync(clickedServer, [GetServer(vm, "b"), GetServer(vm, "c")]);

            // Assert
            Assert.Equal(["a"], _preset.BlockedServerKeys);
        }

        [Fact]
        public async Task Test_SetServersBlocked_KeepsListOrder()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();

            vm.SortServerItems("Blocked", ListSortDirection.Descending);

            List<PresetServerModel> orderBefore = [.. vm.PresetServers];

            // Act
            await vm.SetSelectedServersBlockedAsync([GetServer(vm, "b")], true);

            // Assert
            Assert.Equal(orderBefore, vm.PresetServers);
        }

        [Fact]
        public async Task Test_SetServersBlocked_NoChangeKeepsAppliedPreset()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();

            _mainVm.SelectedPreset = _preset;

            // Act
            await vm.SetAllServersBlockedAsync(false);

            // Assert
            _jsonSetting.Verify(i => i.SaveSettingsAsync(), Times.Never);
            Assert.Equal(_preset, _mainVm.SelectedPreset);
        }

        [Fact]
        public async Task Test_SetServersBlocked_DoesNothingWithoutPreset()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();

            vm.SelectedPresetItem = null;

            // Act
            await vm.SetAllServersBlockedAsync(true);

            // Assert
            _jsonSetting.Verify(i => i.SaveSettingsAsync(), Times.Never);
        }

        [Fact]
        public async Task Test_SetServersBlocked_PresetDeselectedDuringSave()
        {
            // Arrange
            PresetManagerWindowViewModel vm = CreateViewModel();
            TaskCompletionSource<bool> save = new();

            _jsonSetting.Setup(i => i.SaveSettingsAsync()).Returns(save.Task);

            // Act
            Task blocking = vm.SetAllServersBlockedAsync(true);

            vm.SelectedPresetItem = null;
            save.SetResult(true);

            await blocking;

            // Assert
            Assert.Equal(["a", "b", "c", "d"], _preset.BlockedServerKeys);
        }

        private PresetManagerWindowViewModel CreateViewModel()
        {
            return new PresetManagerWindowViewModel(
                _mainVm,
                _jsonSetting.Object,
                _messageBoxService.Object,
                _localizationService.Object
                );
        }

        private static PresetServerModel GetServer(PresetManagerWindowViewModel vm, string key)
        {
            return vm.PresetServers.Single(server => server.Key == key);
        }

        private static ServerModel CreateServer(string name, string? description = null)
        {
            return new ServerModel
            {
                Name = name,
                Description = description ?? $"Server {name}",
                RelayModels = [new RelayModel { IPv4 = "127.0.0.1" }],
            };
        }
    }
}
