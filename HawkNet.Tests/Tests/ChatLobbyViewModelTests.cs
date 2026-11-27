using HawkNet.Core.Shared;
using HawkNet.CoreUx.Common.Services;
using HawkNet.CoreUx.Common.ViewModels;
using HawkNet.CoreUx.Server.Services;
using HawkNet.CoreUx.Server.ViewModels;
using Xunit;

namespace HawkNet.Tests
{
	public class ChatLobbyViewModelTests
	{
		/// <summary>Verifies that the roster sorts by display name and breaks ties by player ID.</summary>
		[Fact]
		public void ApplyPlayersSortsMembersByDisplayNameAscendingThenPlayerId()
		{
			var viewModel = new ChatLobbyViewModel(new MockChatLobbyRuntime(new ChatLobbySnapshot()));

			viewModel.ApplyPlayers(
			[
				new ChatLobbyPlayer { PlayerId = 3, DisplayName = "zulu", IsReady = false },
				new ChatLobbyPlayer { PlayerId = 2, DisplayName = "Alpha", IsReady = true },
				new ChatLobbyPlayer { PlayerId = 1, DisplayName = "alpha", IsReady = false }
			]);

			Assert.Equal([1, 2, 3], viewModel.Members.Select(member => member.PlayerId).ToArray());
			Assert.Equal(3, viewModel.PlayerCount);
			Assert.Equal(1, viewModel.ReadyPlayerCount);
			Assert.Equal("3 / 64", viewModel.PlayerCountText);
			Assert.Equal("1 ready", viewModel.ReadyCountText);
			Assert.Equal("[1][alpha]", viewModel.Members[0].DisplayLabel);
		}

		/// <summary>Verifies that readiness updates are applied to existing lobby members.</summary>
		[Fact]
		public void ApplyReadyStateUpdatesExistingMemberReadiness()
		{
			var viewModel = new ChatLobbyViewModel(new MockChatLobbyRuntime(new ChatLobbySnapshot()));
			viewModel.ApplyPlayers(
			[
				new ChatLobbyPlayer { PlayerId = 1, DisplayName = "Alpha", IsReady = false }
			]);

			viewModel.ApplyReadyState(new ChatLobbyReadyStateResponse
			{
				Players =
				[
					new ChatLobbyReadyPlayer { PlayerId = 1, DisplayName = "Alpha", IsReady = true }
				]
			});

			Assert.True(viewModel.Members.Single().IsReady);
			Assert.Equal("Ready", viewModel.Members.Single().ReadyText);
			Assert.Equal(1, viewModel.ReadyPlayerCount);
		}

		/// <summary>Verifies that the displayed chat history is ordered by timestamp.</summary>
		[Fact]
		public void ApplyChatHistorySortsMessagesByTimestamp()
		{
			var viewModel = new ChatLobbyViewModel(new MockChatLobbyRuntime(new ChatLobbySnapshot()));
			var later = DateTime.UtcNow;
			var earlier = later.AddMinutes(-1);

			viewModel.ApplyChatHistory(
			[
				new ChatEntry(2, "Bravo", later, "second"),
				new ChatEntry(1, "Alpha", earlier, "first")
			]);

			Assert.Equal(["first", "second"], viewModel.ChatMessages.Select(message => message.Message).ToArray());
		}

		/// <summary>Verifies that server messages use the admin label and player messages identify the sender.</summary>
		[Fact]
		public void ChatMessagesUseAdminLabelForServerMessagesAndPlayerIdLabelsForPlayers()
		{
			var admin = new ChatMessageViewModel(0, "Server", DateTime.UtcNow, "admin message");
			var player = new ChatMessageViewModel(42, "Nova", DateTime.UtcNow, "player message");

			Assert.Equal("Admin", admin.SenderLabel);
			Assert.Equal("[42][Nova]", player.SenderLabel);
			Assert.NotSame(admin.SenderBrush, player.SenderBrush);
		}

		/// <summary>Verifies that sending a pending message clears the input after success.</summary>
		[Fact]
		public async Task SendMessageCommandSendsPendingMessageAndClearsInput()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot());
			var viewModel = new ChatLobbyViewModel(runtime)
			{
				PendingMessage = " hello lobby "
			};

			await viewModel.Initialization;
			viewModel.SendMessageCommand.Execute(null);
			await Task.Delay(25);

			Assert.Equal(["hello lobby"], runtime.SentMessages);
			Assert.Equal(string.Empty, viewModel.PendingMessage);
		}

		/// <summary>Verifies that the initial lobby view reflects the injected runtime snapshot.</summary>
		[Fact]
		public async Task ConstructorAppliesInjectedRuntimeSnapshot()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot
			{
				MaxPlayers = 12,
				Players =
				[
					new ChatLobbyPlayer { PlayerId = 4, DisplayName = "Delta", IsReady = true }
				],
				ChatHistory =
				[
					new ChatEntry(4, "Delta", DateTime.UtcNow, "real snapshot")
				],
				ReadyState = new ChatLobbyReadyStateResponse
				{
					Players =
					[
						new ChatLobbyReadyPlayer { PlayerId = 4, DisplayName = "Delta", IsReady = true }
					],
					ReadyPlayerCount = 1,
					RequiredReadyPlayerCount = 1,
					ReadyPercentage = 100f
				}
			});

			var viewModel = new ChatLobbyViewModel(runtime);

			await viewModel.Initialization;

			Assert.Equal("1 / 12", viewModel.PlayerCountText);
			Assert.Equal("1 ready", viewModel.ReadyCountText);
			Assert.Equal("real snapshot", Assert.Single(viewModel.ChatMessages).Message);
		}

		/// <summary>Verifies that a countdown change updates the displayed countdown.</summary>
		[Fact]
		public async Task CountdownChangesUpdateCountdownText()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot());
			var viewModel = new ChatLobbyViewModel(runtime);
			await viewModel.Initialization;

			runtime.ApplyCountdown(new ChatLobbyCountdownResponse
			{
				Status = ChatLobbyCountdownStatus.Started,
				RemainingSeconds = 4.2f
			});

			Assert.Equal("Started: 5s", viewModel.CountdownText);

			runtime.ApplyCountdown(null);

			Assert.Equal("No countdown", viewModel.CountdownText);
		}

		/// <summary>Verifies that a failed send preserves the message for retry.</summary>
		[Fact]
		public async Task SendMessageCommandKeepsPendingMessageWhenRuntimeFails()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot())
			{
				SendMessageOverride = (_, _) => throw new InvalidOperationException("offline")
			};
			var viewModel = new ChatLobbyViewModel(runtime)
			{
				PendingMessage = "keep me"
			};

			await viewModel.Initialization;
			viewModel.SendMessageCommand.Execute(null);
			await Task.Delay(25);

			Assert.Equal("keep me", viewModel.PendingMessage);
			Assert.Contains("offline", viewModel.StatusMessage);
		}

		/// <summary>Verifies that the loading request waits for the runtime to start the match.</summary>
		[Fact]
		public async Task StartMatchCommandRaisesLoadingRequestThatWaitsForRuntime()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot());
			var viewModel = new ChatLobbyViewModel(runtime);
			LoadingTransitionRequest? request = null;
			viewModel.MatchStartRequested += (_, transitionRequest) => request = transitionRequest;

			await viewModel.Initialization;
			viewModel.StartMatchCommand.Execute(null);

			Assert.NotNull(request);
			await request!.WaitForReadyAsync(CancellationToken.None);
			Assert.Equal(1, runtime.StartMatchRequestCount);
		}

		/// <summary>Verifies that an incoming snapshot refreshes lobby membership and status.</summary>
		[Fact]
		public async Task RuntimeSnapshotChangesUpdateMembersAndStatus()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot());
			var viewModel = new ChatLobbyViewModel(runtime);
			await viewModel.Initialization;

			runtime.ApplySnapshot(new ChatLobbySnapshot
			{
				Players =
				[
					new ChatLobbyPlayer { PlayerId = 9, DisplayName = "Nine", IsReady = false }
				]
			});

			Assert.Equal("[9][Nine]", Assert.Single(viewModel.Members).DisplayLabel);
			Assert.Equal("[9][Nine] joined.", viewModel.StatusMessage);
		}

		/// <summary>Verifies that incoming chat updates the conversation and its status.</summary>
		[Fact]
		public async Task RuntimeChatMessagesUpdateChatAndStatus()
		{
			var runtime = new MockChatLobbyRuntime(new ChatLobbySnapshot());
			var viewModel = new ChatLobbyViewModel(runtime);
			await viewModel.Initialization;

			runtime.AddChatMessage(new ChatEntry(7, "Seven", DateTime.UtcNow, "hello"));

			Assert.Equal("hello", Assert.Single(viewModel.ChatMessages).Message);
			Assert.Equal("[7][Seven] sent a message.", viewModel.StatusMessage);
		}

		/// <summary>Verifies that the stop command asks the host to stop the server.</summary>
		[Fact]
		public async Task StopServerCommandRaisesStopServerRequest()
		{
			var viewModel = new ChatLobbyViewModel(new MockChatLobbyRuntime(new ChatLobbySnapshot()));
			int requests = 0;
			viewModel.StopServerRequested += (_, _) => requests++;

			await viewModel.Initialization;
			viewModel.StopServerCommand.Execute(null);

			Assert.Equal(1, requests);
		}
	}
}
