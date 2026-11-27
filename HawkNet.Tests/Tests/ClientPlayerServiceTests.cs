using HawkNet.Core;
using HawkNet.Core.Client;
using Xunit;

namespace HawkNet.Tests
{
	public class ClientPlayerServiceTests
	{
		/// <summary>Verifies that connecting initializes the current player's identity.</summary>
		[Fact]
		public async Task ConnectedEventInitializesCurrentPlayer()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);

			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			Assert.Equal(new ClientPlayerData(7, "Player 7"), playerService.CurrentPlayer);
		}

		/// <summary>Verifies that reconnecting the same player preserves the display name.</summary>
		[Fact]
		public async Task ReconnectedEventPreservesExistingDisplayNameForSamePlayer()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));
			await playerService.ChangeDisplayNameAsync("Nova");

			await dispatcher.DispatchAsync(new ClientReconnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			Assert.Equal(new ClientPlayerData(7, "Nova"), playerService.CurrentPlayer);
		}

		/// <summary>Verifies that a different player ID on reconnect replaces the local identity.</summary>
		[Fact]
		public async Task ReconnectedEventReplacesCurrentPlayerWhenPlayerIdChanges()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			await dispatcher.DispatchAsync(new ClientReconnectedEvent(8, "chat_lobby", Array.Empty<byte>()));

			Assert.Equal(new ClientPlayerData(8, "Player 8"), playerService.CurrentPlayer);
		}

		/// <summary>Verifies that changing the display name updates the player and raises an event.</summary>
		[Fact]
		public async Task ChangeDisplayNameAsyncUpdatesCurrentPlayerAndDispatchesEvent()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);
			ClientDisplayNameChangedEvent? changedEvent = null;
			dispatcher.Subscribe<ClientDisplayNameChangedEvent>((gameEvent, _) =>
			{
				changedEvent = gameEvent;
				return Task.CompletedTask;
			});
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			await playerService.ChangeDisplayNameAsync("  Nova  ");

			Assert.Equal(new ClientPlayerData(7, "Nova"), playerService.CurrentPlayer);
			Assert.NotNull(changedEvent);
			Assert.Equal(7, changedEvent.Value.PlayerId);
			Assert.Equal("Nova", changedEvent.Value.DisplayName);
		}

		/// <summary>Verifies that a whitespace-only display name is rejected.</summary>
		[Fact]
		public async Task ChangeDisplayNameAsyncRejectsWhitespaceName()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			await Assert.ThrowsAsync<ArgumentException>(() => playerService.ChangeDisplayNameAsync("   "));
		}

		/// <summary>Verifies that a name change before player initialization throws.</summary>
		[Fact]
		public async Task ChangeDisplayNameAsyncBeforePlayerKnownThrows()
		{
			var dispatcher = new EventDispatcher();
			using var playerService = new ClientPlayerService(dispatcher);

			await Assert.ThrowsAsync<InvalidOperationException>(() => playerService.ChangeDisplayNameAsync("Nova"));
		}
	}
}
