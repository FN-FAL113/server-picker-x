using Moq;
using ServerPickerX.Services.Loggers;
using ServerPickerX.Services.MessageBoxes;
using ServerPickerX.Services.Pings;
using ServerPickerX.Services.Servers;
using ServerPickerX.Services.SystemFirewalls;
using ServerPickerX.Settings;
using ServerPickerX.ViewModels;
using ServerPickerX.Factories.Models;
using MsBox.Avalonia.Enums;
using System.Reflection;
using System.Collections.ObjectModel;
using System.Net;
using ServerPickerX.Models;
using ServerPickerX.Services.Localizations;
using ServerPickerX.Services.Themes;

namespace ServerPickerX.Tests.ViewModels
{
    public class MainWindowViewModelTest
    {
        private readonly Mock<ILoggerService> _loggerService;
        private readonly Mock<IMessageBoxService> _messageBoxService;
        private readonly Mock<ILocalizationService> _localizationService;
        private readonly Mock<IServerDataService> _serverDataService;
        private readonly Mock<ISystemFirewallService> _systemFirewallService;
        private readonly Mock<IPingService> _pingService;
        private readonly Mock<IThemeService> _themeService;
        private readonly Mock<JsonSetting> _jsonSetting;
        private readonly MainWindowViewModel _vm;

        // This constructor acts as the setup function
        public MainWindowViewModelTest()
        {
            _loggerService = new Mock<ILoggerService>();
            _messageBoxService = new Mock<IMessageBoxService>();
            _localizationService = new Mock<ILocalizationService>();
            _serverDataService = new Mock<IServerDataService>();
            _systemFirewallService = new Mock<ISystemFirewallService>();
            _pingService = new Mock<IPingService>();
            _themeService = new Mock<IThemeService>();
            _jsonSetting = new Mock<JsonSetting>();

            // Every relay answers, the ping service itself is tested on its own
            _pingService
                .Setup(i => i.SendPingAsync(It.IsAny<IPAddress>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(1L);

            _vm = new MainWindowViewModel(
                _loggerService.Object,
                _messageBoxService.Object,
                _localizationService.Object,
                _serverDataService.Object,
                _systemFirewallService.Object,
                _pingService.Object,
                _themeService.Object,
                _jsonSetting.Object
                );
        }

        [Fact]
        public async Task Test_LoadServers_CollectionIsNotEmptyAndIsInitialized()
        {
            // Arrange
            ServerData serverData = new() {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            Assert.NotEmpty(_vm.FilteredServerModels);
            Assert.True(_vm.ServerModelsInitialized);
        }

        [Fact]
        public async Task Test_LoadServers_CollectionIsEmptyAndNotInitialized()
        {
            // Arrange
            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(false));

            // Act
            await _vm.LoadServersAsync();

            // Assert
            Assert.Empty(_vm.ServerModels);
            Assert.Empty(_vm.FilteredServerModels);
            Assert.False(_vm.ServerModelsInitialized);
        }

        [Fact]
        public async Task Test_ClusterUnclusterServers_UpdatesServerModelsBasedOnJsonSetting()
        {
            // Arrange
            // Test servers are unclustered by default
            JsonSetting setting = (JsonSetting)ReflectGetField(_vm, "_jsonSetting");
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            _vm.ServersLoaded = true;

            // mock method with fake data
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.ClusterUnclusterServersAsync();

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            Assert.NotEmpty(_vm.FilteredServerModels);
            Assert.False(setting.is_clustered);
            Assert.Equal(serverData.UnclusteredServers, _vm.ServerModels);

            // Arrange
            // Test servers are clustered
            _jsonSetting.SetupGet(i => i.is_clustered).Returns(true);

            // Act
            await _vm.ClusterUnclusterServersAsync();

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            Assert.NotEmpty(_vm.FilteredServerModels);
            Assert.True(setting.is_clustered);
            Assert.Equal(serverData.ClusteredServers, _vm.ServerModels);
        }

        [Fact]
        public async Task Test_PingServers_UpdatesModelPingAndStatus()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();
            _vm.PingServers(_vm.ServerModels);

            await WaitForPingsAsync(_vm.ServerModels); // Pinging is done in parallel operation and is not awaited

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            Assert.True(_vm.ServerModels[0].Ping?.Contains("ms"));
            Assert.Equal("✅", _vm.ServerModels[0].Status);
        }

        [Fact]
        public async Task Test_PingSelectedServer_UpdatesModelPingAndStatus()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();
            _vm.SelectedDataGridServerModel = _vm.ServerModels[0];
            _vm.PingSelectedServer();

            await WaitForPingsAsync(_vm.ServerModels); // Pinging is done in parallel operation and is not awaited

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            var model = _vm.SelectedDataGridServerModel;
            Assert.True(_vm.SelectedDataGridServerModel.Ping?.Contains("ms"));
            Assert.Equal("✅", _vm.ServerModels[0].Status);
        }

        [Fact]
        public async Task Test_BlockAllAsync_WithServers()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();

            _systemFirewallService.Setup(i => i.BlockServersAsync(_vm.ServerModels))
                .Callback((ObservableCollection<ServerModel> serverModels) => {
                    // Clear model relays to simulate a failed ICMP ping
                    foreach (var server in serverModels)
                    {
                        server.RelayModels.Clear();
                    }
                })
                .Returns(Task.CompletedTask);

            var result = await _vm.BlockAllAsync();

            await Task.Delay(70);

            // Assert
            // Verify method is invoked
            _systemFirewallService.Verify(i => i.BlockServersAsync(_vm.ServerModels), Times.Once);
            Assert.NotEmpty(_vm.ServerModels);
            Assert.True(result);
            foreach (var server in _vm.ServerModels)
            {
                Assert.Empty(server.Ping);
                Assert.Equal("❌", server.Status);
            }
        }

        [Fact]
        public async Task Test_BlockAllAsync_NoServers()
        {
            // Arrange - Server Models empty by default

            // Act
            var result = await _vm.BlockAllAsync();

            // Assert
            // Verify method is not invoked
            _systemFirewallService.Verify(i => i.BlockServersAsync(It.IsAny<ObservableCollection<ServerModel>>()), Times.Never); 
            Assert.False(result);
        }

        [Fact]
        public async Task Test_BlockSelectedAsync_WithSelection()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // mock methods with fake results
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();

            // The unselected servers are only pinged by loading, which is not awaited
            await WaitForPingsAsync(_vm.ServerModels);

            ObservableCollection<ServerModel> selectedServers = [_vm.ServerModels[0], _vm.ServerModels[2]];

            _systemFirewallService.Setup(i => i.BlockServersAsync(selectedServers))
                .Callback((ObservableCollection<ServerModel> serverModels) => {
                    // Clear model relays to simulate a failed ICMP ping
                    foreach (var server in serverModels)
                    {
                        server.RelayModels.Clear();
                    }
                })
                .Returns(Task.CompletedTask);

            var result = await _vm.BlockSelectedAsync(selectedServers);

            // Assert
            Assert.NotEmpty(_vm.ServerModels);
            _systemFirewallService.Verify(i => i.BlockServersAsync(selectedServers)); // Verify method is invoked
            Assert.True(result);
            foreach (var item in _vm.ServerModels.Select((value, index) => new { value, index }))
            {
                if (item.index is 0 or 2)
                {
                    Assert.Equal("❌", item.value.Status);
                } else
                {
                    Assert.Equal("✅", item.value.Status);
                }
            }
        }

        [Fact]
        public async Task Test_BlockSelectedAsync_EmptySelection()
        {
            // Arrange - Server Models empty by default

            // Act
            var result = await _vm.BlockSelectedAsync(new List<ServerModel>());

            // Assert
            // Verify method is not invoked
            _systemFirewallService.Verify(i => i.BlockServersAsync(It.IsAny<ObservableCollection<ServerModel>>()), Times.Never);
            // Verify method is invoked
            _messageBoxService.Verify(i =>
                i.ShowMessageBoxAsync(
                    _localizationService.Object.GetLocaleValue("MessageBoxInfoTitle"),
                    _localizationService.Object.GetLocaleValue("SelectOneServerToBlockDialogue")
                ),
                Times.Once()
            );
            Assert.False(result);
        }

        [Fact]
        public async Task Test_UnblockAllAsync_WithServers()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };
            _serverDataService.Setup(i => i.LoadServersAsync()).Returns(Task.FromResult(true));
            _serverDataService.Setup(i => i.GetServerData()).Returns(serverData);

            // Act
            await _vm.LoadServersAsync();

            _systemFirewallService.Setup(i => i.UnblockServersAsync(_vm.ServerModels)).Returns(Task.CompletedTask);

            var result = await _vm.UnblockAllAsync();

            await WaitForPingsAsync(_vm.ServerModels); // ping operations are fire-and-forget (background tasks)

            // Assert
            Assert.True(result);
            foreach (var srv in _vm.ServerModels)
            {
                Assert.Equal("✅", srv.Status);
            }
        }

        [Fact]
        public async Task Test_UnblockAllAsync_NoServers()
        {
            // Arrange – ServerModels is empty by default

            // Act
            var result = await _vm.UnblockAllAsync();

            // Assert
            // Verify method is not invoked
            _systemFirewallService.Verify(i => i.UnblockServersAsync(It.IsAny<ObservableCollection<ServerModel>>()), Times.Never());
            Assert.False(result);
        }

        [Fact]
        public async Task Test_UnblockSelectedAsync_WithSelection()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };

            // Act
            List<ServerModel> selected = [serverData.ClusteredServers[0], serverData.ClusteredServers[2]];

            _systemFirewallService.Setup(i => i.UnblockServersAsync(It.IsAny<ObservableCollection<ServerModel>>()))
                .Returns(Task.CompletedTask);

            var result = await _vm.UnblockSelectedAsync(selected);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public async Task Test_UnblockSelectedAsync_EmptySelection()
        {
            var emptyList = new List<ServerModel>();

            // Act
            var result = await _vm.UnblockSelectedAsync(emptyList);

            // Assert
            // Verify method is not invoked
            _systemFirewallService.Verify(i => i.UnblockServersAsync(It.IsAny<ObservableCollection<ServerModel>>()), Times.Never);
            _messageBoxService.Verify(i => 
                i.ShowMessageBoxAsync(
                    _localizationService.Object.GetLocaleValue("MessageBoxInfoTitle"),
                    _localizationService.Object.GetLocaleValue("SelectOneServerToUnblockDialogue")
                ), 
                Times.Once()
            );
            Assert.False(result);
        }

        [Fact]
        public async Task Test_PerformOperationAsync_PendingOperation()
        {
            // Arrange
            _vm.PendingOperation = true;

            var serverModels = new ObservableCollection<ServerModel>(new List<ServerModel> { new ServerModel() });

            // Act
            var result = await _vm.PerformOperationAsync(true, serverModels);

            // Assert
            Assert.False(result);
            _messageBoxService.Verify(i => 
                i.ShowMessageBoxAsync(
                    _localizationService.Object.GetLocaleValue("MessageBoxInfoTitle"),
                    _localizationService.Object.GetLocaleValue("PendingOperationDialogue"),
                    Icon.Setting
                ), 
                Times.Once()
            );
        }

        [Fact]
        public async Task Test_PerformOperationAsync_Blocking_Success()
        {
            // Arrange
            ObservableCollection<ServerModel> serverModels = [new ServerModel(), new ServerModel()];

            _systemFirewallService.Setup(i => i.BlockServersAsync(serverModels)).Returns(Task.CompletedTask);

            // Act
            var result = await _vm.PerformOperationAsync(true, serverModels);

            await Task.Delay(70); // ping operations are fire-and-forget (background tasks)

            // Assert
            Assert.True(result);
            foreach (var srv in serverModels)
            {
                Assert.Empty(srv.Ping);
                Assert.Equal("❌", srv.Status);
            }
        }

        [Fact]
        public async Task Test_PerformOperationAsync_Unblocking_Success()
        {
            // Arrange
            ServerData serverData = new()
            {
                ClusteredServers = ServerModelFactory.Create(3),
                UnclusteredServers = ServerModelFactory.CreateWithCluster(3),
            };
            ObservableCollection<ServerModel> serverModels = new (serverData.ClusteredServers);

            _systemFirewallService.Setup(i => i.UnblockServersAsync(serverModels)).Returns(Task.CompletedTask);

            // Act
            var result = await _vm.PerformOperationAsync(false, serverModels);

            await WaitForPingsAsync(serverModels); // ping operations are fire-and-forget (background tasks)

            // Assert
            Assert.True(result);
            foreach (var srv in serverModels)
            {
                Assert.Equal("✅", srv.Status);
            }
        }

        [Fact]
        public void Test_GetServerDataService()
        {
            // Arrange
            var service = _vm.GetServerDataService();

            // Act and Assert
            Assert.Same(_serverDataService.Object, service);
        }

        [Fact]
        public async Task Test_SearchText_FilteredServerModels()
        {
            // Arrange
            ServerModel s1 = new() { Name = "Alpha", Description = "Desc Alpha" };
            ServerModel s2 = new() { Name = "Beta", Description = "Desc Beta" };
            ServerModel s3 = new() { Name = "Gamma", Description = "Gamma Zone" };
            _vm.ServerModels.Clear();
            _vm.ServerModels.AddRange(new List<ServerModel> { s1, s2, s3 });

            // Act
            _vm.SearchText = "alpha";
            var filtered = _vm.FilteredServerModels;

            Assert.Single(filtered);
            Assert.Contains(s1, filtered);
        }

        [Fact]
        public void Test_Constructor_LoadsDarkModeFromSettings()
        {
            // Arrange
            _jsonSetting.SetupGet(i => i.dark_mode).Returns(true);

            // Act
            var vm = new MainWindowViewModel(
                _loggerService.Object,
                _messageBoxService.Object,
                _localizationService.Object,
                _serverDataService.Object,
                _systemFirewallService.Object,
                _pingService.Object,
                _themeService.Object,
                _jsonSetting.Object
                );

            // Assert
            Assert.True(vm.IsDarkMode);
        }

        [Fact]
        public async Task Test_ToggleDarkModeAsync_SwitchesAndSavesTheme()
        {
            // Arrange - Dark mode is off by default
            // Keep the dark_mode property stateful so the saved value can be read back
            _jsonSetting.SetupProperty(i => i.dark_mode, false);

            // Act
            await _vm.ToggleDarkModeAsync();

            // Assert
            _themeService.Verify(i => i.SetDarkModeAsync(true), Times.Once);
            Assert.True(_vm.IsDarkMode);
            Assert.True(_jsonSetting.Object.dark_mode);

            // Act - Toggle back to the default theme
            await _vm.ToggleDarkModeAsync();

            // Assert
            _themeService.Verify(i => i.SetDarkModeAsync(false), Times.Once);
            Assert.False(_vm.IsDarkMode);
            Assert.False(_jsonSetting.Object.dark_mode);
            _messageBoxService.Verify(
                i => i.ShowMessageBoxAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Icon>()),
                Times.Never
                );
        }

        [Fact]
        public async Task Test_ToggleDarkModeAsync_KeepsTheme_WhenSwitchFails()
        {
            // Arrange
            _jsonSetting.SetupProperty(i => i.dark_mode, false);
            _themeService
                .Setup(i => i.SetDarkModeAsync(It.IsAny<bool>()))
                .ThrowsAsync(new InvalidOperationException("Theme resource not found"));

            // Act
            await _vm.ToggleDarkModeAsync();

            // Assert
            Assert.False(_vm.IsDarkMode);
            Assert.False(_jsonSetting.Object.dark_mode);
            _loggerService.Verify(i => i.LogErrorAsync(It.IsAny<string>(), "Theme resource not found"), Times.Once);
            _messageBoxService.Verify(
                i => i.ShowMessageBoxAsync("Error", It.IsAny<string>(), It.IsAny<Icon>()),
                Times.Once
                );
        }

        // Pinging is fire-and-forget, a ping is running until its Status is set and Ping no longer reads "Pinging server"
        private static async Task WaitForPingsAsync(IEnumerable<ServerModel> serverModels)
        {
            var timeout = Task.Delay(TimeSpan.FromSeconds(10));

            while (serverModels.Any(i => i.Status == null || i.Ping == "Pinging server"))
            {
                Assert.False(timeout.IsCompleted, "Timed out waiting for the servers to be pinged");

                await Task.Delay(10);
            }
        }

        public object ReflectGetField(object obj, string propertyName)
        {
            FieldInfo prop = obj.GetType().GetField(
                propertyName,
                BindingFlags.Instance | BindingFlags.NonPublic
                )!;

            return prop?.GetValue(obj);
        }
    }
}

