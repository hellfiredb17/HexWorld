using System.Text;
using HawkNet.Core;
using HawkNet.Core.Shared;
using HawkNet.Core.Server;
using Xunit;

namespace HawkNet.Tests
{
	public class InboundMessageRouterTests
	{
		/// <summary>Verifies that routing player input publishes its input event.</summary>
		[Fact]
		public async Task RoutePlayerInputPublishesPlayerInputEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			PlayerInputReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<PlayerInputReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payloadBytes = Encoding.UTF8.GetBytes("input");

			bool routed = await router.RouteAsync(42, PacketType.PlayerInput, payloadBytes);

			Assert.True(routed);
			Assert.NotNull(receivedEvent);
			Assert.Equal(42, receivedEvent.Value.PlayerId);
			Assert.Equal(payloadBytes, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that routing chat publishes its chat event.</summary>
		[Fact]
		public async Task RouteChatMessagePublishesChatEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			ChatMessageReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<ChatMessageReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payloadBytes = Encoding.UTF8.GetBytes("chat");

			bool routed = await router.RouteAsync(7, PacketType.ChatMessage, payloadBytes);

			Assert.True(routed);
			Assert.NotNull(receivedEvent);
			Assert.Equal(7, receivedEvent.Value.PlayerId);
			Assert.Equal(payloadBytes, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that routing a display-name update publishes its identity event.</summary>
		[Fact]
		public async Task RouteDisplayNameUpdatePublishesDisplayNameEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			DisplayNameUpdateReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<DisplayNameUpdateReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payloadBytes = Encoding.UTF8.GetBytes("Pilot");

			bool routed = await router.RouteAsync(9, PacketType.DisplayNameUpdate, payloadBytes);

			Assert.True(routed);
			Assert.NotNull(receivedEvent);
			Assert.Equal(9, receivedEvent.Value.PlayerId);
			Assert.Equal(payloadBytes, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that routing a match command publishes its command event.</summary>
		[Fact]
		public async Task RouteMatchCommandRequestPublishesMatchCommandEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var codec = new JsonPayloadCodec();
			var router = new InboundMessageRouter(eventDispatcher, payloadCodec: codec);
			MatchCommandReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<MatchCommandReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] commandPayload = [1, 2, 3];
			byte[] payloadBytes = codec.Encode(new MatchCommandRequest
			{
				CommandId = "move",
				Payload = commandPayload
			});

			bool routed = await router.RouteAsync(11, PacketType.MatchCommandRequest, payloadBytes);

			Assert.True(routed);
			Assert.NotNull(receivedEvent);
			Assert.Equal(11, receivedEvent.Value.PlayerId);
			Assert.Equal("move", receivedEvent.Value.CommandId);
			Assert.Equal(commandPayload, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that an invalid match command publishes a rejection event.</summary>
		[Fact]
		public async Task RouteInvalidMatchCommandRequestPublishesRejectedEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			MatchCommandRejectedEvent? rejectedEvent = null;
			eventDispatcher.Subscribe<MatchCommandRejectedEvent>((gameEvent, _) =>
			{
				rejectedEvent = gameEvent;
				return Task.CompletedTask;
			});

			bool routed = await router.RouteAsync(11, PacketType.MatchCommandRequest, [1, 2, 3]);

			Assert.False(routed);
			Assert.NotNull(rejectedEvent);
			Assert.Equal(11, rejectedEvent.Value.PlayerId);
			Assert.Contains("Invalid", rejectedEvent.Value.Reason);
		}

		/// <summary>Verifies that routing a game state message publishes its decoded event.</summary>
		[Fact]
		public async Task RouteGameStateMessagePublishesGameStateMessageEvent()
		{
			var eventDispatcher = new EventDispatcher();
			var codec = new JsonPayloadCodec();
			var router = new InboundMessageRouter(eventDispatcher, payloadCodec: codec);
			GameStateMessageReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<GameStateMessageReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] messagePayload = [1, 2, 3];
			byte[] payloadBytes = GameStateMessageProtocol.Encode(new GameStateMessage
			{
				MessageId = "game.move",
				Payload = messagePayload
			}, codec);

			bool routed = await router.RouteAsync(11, PacketType.GameStateMessage, payloadBytes);

			Assert.True(routed);
			Assert.NotNull(receivedEvent);
			Assert.Equal(11, receivedEvent.Value.PlayerId);
			Assert.Equal("game.move", receivedEvent.Value.MessageId);
			Assert.Equal(messagePayload, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that routing a malformed game state message reports failure.</summary>
		[Fact]
		public async Task RouteInvalidGameStateMessageReturnsFalse()
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			GameStateMessageReceivedEvent? receivedEvent = null;
			eventDispatcher.Subscribe<GameStateMessageReceivedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});

			bool routed = await router.RouteAsync(11, PacketType.GameStateMessage, [1, 2, 3]);

			Assert.False(routed);
			Assert.Null(receivedEvent);
		}

		/// <summary>Verifies that non-gameplay packets produce no gameplay events.</summary>
		[Theory]
		[InlineData(PacketType.HeartBeat)]
		[InlineData(PacketType.ReconnectRequest)]
		[InlineData(PacketType.Unknown)]
		public async Task RouteNonGameplayPacketsDoNotPublishGameplayEvents(PacketType packetType)
		{
			var eventDispatcher = new EventDispatcher();
			var router = new InboundMessageRouter(eventDispatcher);
			int gameplayEventCount = 0;
			eventDispatcher.Subscribe<PlayerInputReceivedEvent>((_, _) =>
			{
				gameplayEventCount++;
				return Task.CompletedTask;
			});
			eventDispatcher.Subscribe<ChatMessageReceivedEvent>((_, _) =>
			{
				gameplayEventCount++;
				return Task.CompletedTask;
			});

			bool routed = await router.RouteAsync(1, packetType, Array.Empty<byte>());

			Assert.False(routed);
			Assert.Equal(0, gameplayEventCount);
		}
	}
}
