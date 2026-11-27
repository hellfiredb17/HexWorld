using HawkNet.CoreUx.Common.Services;
using HawkNet.CoreUx.Common.ViewModels;
using HawkNet.CoreUx.Server.Services;
using HawkNet.CoreUx.Server.ViewModels;
using HawkNet.Core.Server;
using Xunit;

namespace HawkNet.Tests
{
	public class MainViewModelTests
	{
		/// <summary>Verifies that the lobby and match transitions pass through the loading screen.</summary>
		[Fact]
		public async Task MockFlowCanMoveFromLobbyToMatchAndBackThroughLoading()
		{
			var viewModel = new MainViewModel(CreateFastFlowConfig());
			viewModel.ServerSettings.StartServerCommand.Execute(null);
			Assert.IsType<LoadingScreenViewModel>(viewModel.CurrentViewModel);

			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			var lobby = Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);

			lobby.StartMatchCommand.Execute(null);
			Assert.IsType<LoadingScreenViewModel>(viewModel.CurrentViewModel);

			await WaitForCurrentViewModelAsync<ServerMatchViewModel>(viewModel);
			var match = Assert.IsType<ServerMatchViewModel>(viewModel.CurrentViewModel);

			match.StopMatchCommand.Execute(null);
			Assert.IsType<LoadingScreenViewModel>(viewModel.CurrentViewModel);

			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that the loading flow uses the configured transition target.</summary>
		[Fact]
		public async Task MockFlowUsesConfiguredTransitionTarget()
		{
			var config = CreateFastFlowConfig();
			config.Transitions[TransitionKeys.StartMatch] = config.Transitions[TransitionKeys.StartMatch] with
			{
				To = ScreenKeys.ChatLobby,
				HeaderText = "Skipping Match"
			};
			var viewModel = new MainViewModel(config);
			viewModel.ServerSettings.StartServerCommand.Execute(null);
			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			var lobby = Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);

			lobby.StartMatchCommand.Execute(null);
			var loading = Assert.IsType<LoadingScreenViewModel>(viewModel.CurrentViewModel);
			Assert.Equal("Skipping Match", loading.HeaderText);

			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that a match-started event opens the server match view.</summary>
		[Fact]
		public async Task ChatLobbyRuntimeMatchStartedNavigatesServerUiToMatch()
		{
			var runtime = new MockChatLobbyRuntime();
			var viewModel = new MainViewModel(
				CreateFastFlowConfig(),
				new GameHostConfig(),
				new MockServerLauncher(),
				() => runtime,
				() => new MockServerMatchRuntime());
			viewModel.ServerSettings.StartServerCommand.Execute(null);
			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);

			runtime.CompleteMatchStart();

			await WaitForCurrentViewModelAsync<ServerMatchViewModel>(viewModel);
			Assert.IsType<ServerMatchViewModel>(viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that a failed server start restores settings and shows the error.</summary>
		[Fact]
		public async Task ServerStartFailureReturnsToSettingsAndShowsErrorPopup()
		{
			var viewModel = new MainViewModel(
				CreateFastFlowConfig(),
				new GameHostConfig(),
				new ThrowingServerLauncher("Nope."));

			viewModel.ServerSettings.StartServerCommand.Execute(null);

			await WaitForErrorPopupAsync(viewModel);
			Assert.Same(viewModel.ServerSettings, viewModel.CurrentViewModel);
			Assert.True(viewModel.HasErrorPopup);
			Assert.NotNull(viewModel.ErrorPopup);
			Assert.Equal("Server Start Failed", viewModel.ErrorPopup.Title);
			Assert.Equal("Nope.", viewModel.ErrorPopup.Message);
			Assert.Equal("Start failed: Nope.", viewModel.ServerSettings.StatusMessage);

			viewModel.ErrorPopup.DismissCommand.Execute(null);

			Assert.False(viewModel.HasErrorPopup);
			Assert.Null(viewModel.ErrorPopup);
		}

		/// <summary>Verifies that the loading screen stays visible until server startup completes.</summary>
		[Fact]
		public async Task ServerStartRequestShowsLoadingUntilLauncherCompletes()
		{
			var launcher = new BlockingServerLauncher();
			var viewModel = new MainViewModel(
				CreateFastFlowConfig(),
				new GameHostConfig(),
				launcher);

			viewModel.ServerSettings.StartServerCommand.Execute(null);

			await launcher.Started.Task;
			var loading = Assert.IsType<LoadingScreenViewModel>(viewModel.CurrentViewModel);
			Assert.Equal("Starting Server", loading.HeaderText);

			launcher.Complete();

			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that a stop request stops the server and returns to settings.</summary>
		[Fact]
		public async Task StopServerRequestStopsLauncherAndReturnsToSettings()
		{
			var launcher = new MockServerLauncher();
			var viewModel = new MainViewModel(
				CreateFastFlowConfig(),
				new GameHostConfig(),
				launcher);
			viewModel.ServerSettings.StartServerCommand.Execute(null);
			await WaitForCurrentViewModelAsync<ChatLobbyViewModel>(viewModel);
			var lobby = Assert.IsType<ChatLobbyViewModel>(viewModel.CurrentViewModel);

			lobby.StopServerCommand.Execute(null);

			await WaitForCurrentViewModelAsync<ServerSettingsViewModel>(viewModel);
			Assert.Equal(1, launcher.StopRequestCount);
			Assert.Same(viewModel.ServerSettings, viewModel.CurrentViewModel);
			Assert.Equal("Server stopped.", viewModel.ServerSettings.StatusMessage);
		}

		/// <summary>Verifies that creating a server from the menu opens server settings.</summary>
		[Fact]
		public void MainMenuCreateServerNavigatesToServerSettings()
		{
			var config = CreateFastFlowConfig() with
			{
				InitialView = ScreenKeys.MainMenu
			};
			var viewModel = new MainViewModel(config);
			Assert.IsType<MainMenuViewModel>(viewModel.CurrentViewModel);

			viewModel.MainMenu.CreateServerCommand.Execute(null);

			Assert.Same(viewModel.ServerSettings, viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that navigating back from server settings restores the main menu.</summary>
		[Fact]
		public void ServerSettingsBackNavigatesToMainMenu()
		{
			var viewModel = new MainViewModel(CreateFastFlowConfig() with
			{
				InitialView = ScreenKeys.MainMenu
			});
			viewModel.MainMenu.CreateServerCommand.Execute(null);
			Assert.Same(viewModel.ServerSettings, viewModel.CurrentViewModel);

			viewModel.ServerSettings.BackCommand.Execute(null);

			Assert.Same(viewModel.MainMenu, viewModel.CurrentViewModel);
		}

		/// <summary>Verifies that finding a lobby from the menu raises the discovery request.</summary>
		[Fact]
		public void MainMenuFindLobbyRaisesRequest()
		{
			var config = CreateFastFlowConfig() with
			{
				InitialView = ScreenKeys.MainMenu
			};
			var viewModel = new MainViewModel(config);
			var raised = false;
			viewModel.FindLobbyRequested += (_, _) => raised = true;

			viewModel.MainMenu.FindLobbyCommand.Execute(null);

			Assert.True(raised);
		}

		private static async Task WaitForCurrentViewModelAsync<T>(MainViewModel viewModel)
		{
			var timeoutAt = DateTime.UtcNow.AddSeconds(3);
			while (DateTime.UtcNow < timeoutAt)
			{
				if (viewModel.CurrentViewModel is T)
				{
					return;
				}

				await Task.Delay(25);
			}

			Assert.Fail($"Timed out waiting for {typeof(T).Name}.");
		}

		private static async Task WaitForErrorPopupAsync(MainViewModel viewModel)
		{
			var timeoutAt = DateTime.UtcNow.AddSeconds(3);
			while (DateTime.UtcNow < timeoutAt)
			{
				if (viewModel.HasErrorPopup)
				{
					return;
				}

				await Task.Delay(25);
			}

			Assert.Fail("Timed out waiting for error popup.");
		}

		private static ScreenFlowConfig CreateFastFlowConfig()
		{
			return ScreenFlowConfig.CreateDefault() with
			{
				DefaultLoadingMilliseconds = 50
			};
		}

		private sealed class ThrowingServerLauncher : IServerLauncher
		{
			private readonly string _message;

			/// <summary>Configures the error reported by the test launcher.</summary>
			public ThrowingServerLauncher(string message)
			{
				_message = message;
			}

			/// <summary>Fails startup with the configured test error.</summary>
			public Task StartAsync(GameHostConfig config, CancellationToken token = default)
			{
				throw new InvalidOperationException(_message);
			}

			/// <summary>Stops the active server.</summary>
			public Task StopAsync(CancellationToken token = default)
			{
				return Task.CompletedTask;
			}
		}

		private sealed class BlockingServerLauncher : IServerLauncher
		{
			private readonly TaskCompletionSource _complete = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			/// <summary>Signals that startup began and waits for the test to release it.</summary>
			public async Task StartAsync(GameHostConfig config, CancellationToken token = default)
			{
				Started.TrySetResult();
				await _complete.Task;
			}

			/// <summary>Stops the active server.</summary>
			public Task StopAsync(CancellationToken token = default)
			{
				return Task.CompletedTask;
			}

			/// <summary>Allows the pending startup operation to finish.</summary>
			public void Complete()
			{
				_complete.TrySetResult();
			}
		}
	}
}
