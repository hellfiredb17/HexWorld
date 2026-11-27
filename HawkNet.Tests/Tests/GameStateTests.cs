using HawkNet.Core;
using HawkNet.Core.Shared;
using HawkNet.Core.Server;
using Xunit;

namespace HawkNet.Tests
{
	public class GameStateTests
	{
		/// <summary>Verifies that sending a state message dispatches an event for the intended player.</summary>
		[Fact]
		public async Task SendMessageAsyncDispatchesSendPlayerMessageEvent()
		{
			var dispatcher = new EventDispatcher();
			var state = new TestGameState(dispatcher);
			SendPlayerMessageEvent? receivedEvent = null;
			dispatcher.Subscribe<SendPlayerMessageEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payload = { 1, 2, 3 };

			await state.SendMessageAsync(12, PacketType.PlayerInput, payload);

			Assert.NotNull(receivedEvent);
			Assert.Equal(12, receivedEvent.Value.PlayerId);
			Assert.Equal(PacketType.PlayerInput, receivedEvent.Value.PacketType);
			Assert.Equal(payload, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that broadcasting a state message dispatches a broadcast event.</summary>
		[Fact]
		public async Task BroadcastAsyncDispatchesBroadcastMessageEvent()
		{
			var dispatcher = new EventDispatcher();
			var state = new TestGameState(dispatcher);
			BroadcastMessageEvent? receivedEvent = null;
			dispatcher.Subscribe<BroadcastMessageEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payload = { 4, 5, 6 };

			await state.BroadcastAsync(PacketType.ChatMessage, payload);

			Assert.NotNull(receivedEvent);
			Assert.Equal(PacketType.ChatMessage, receivedEvent.Value.PacketType);
			Assert.Equal(payload, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that a state transition request publishes its transition event.</summary>
		[Fact]
		public async Task RequestTransitionAsyncDispatchesTransitionRequestEvent()
		{
			var dispatcher = new EventDispatcher();
			var state = new TestGameState(dispatcher);
			GameStateTransitionRequestedEvent? receivedEvent = null;
			dispatcher.Subscribe<GameStateTransitionRequestedEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});
			byte[] payload = { 7, 8, 9 };

			await state.RequestTransitionForTestAsync("match", payload);

			Assert.NotNull(receivedEvent);
			Assert.Equal("match", receivedEvent.Value.ToStateId);
			Assert.Equal(payload, receivedEvent.Value.Payload);
		}

		/// <summary>Verifies that disposing a game state removes its tracked subscriptions.</summary>
		[Fact]
		public async Task DisposeUnsubscribesTrackedSubscriptions()
		{
			var dispatcher = new EventDispatcher();
			var state = new TestGameState(dispatcher);
			state.SubscribeToPlayerInput();

			state.Dispose();
			await dispatcher.DispatchAsync(new PlayerInputReceivedEvent(1, Array.Empty<byte>()));

			Assert.Equal(0, state.PlayerInputCount);
		}

		private sealed class TestGameState : GameState
		{
			public int PlayerInputCount { get; private set; }

			/// <summary>Creates a test state attached to the supplied event dispatcher.</summary>
			public TestGameState(IEventDispatcher eventDispatcher)
				: base(eventDispatcher)
			{
			}

			/// <summary>Completes the test state's entry callback.</summary>
			public override void Enter(byte[] transitionPayload)
			{
			}

			/// <summary>Completes the test state's tick callback.</summary>
			public override void Update(float deltaTime)
			{
			}

			/// <summary>Completes the test state's exit callback.</summary>
			public override void Exit()
			{
			}

			/// <summary>Counts player input events received by this test state.</summary>
			public void SubscribeToPlayerInput()
			{
				Subscribe<PlayerInputReceivedEvent>((_, _) =>
				{
					PlayerInputCount++;
					return Task.CompletedTask;
				});
			}

			/// <summary>Requests a transition through the game state's normal event path.</summary>
			public Task RequestTransitionForTestAsync(string toStateId, byte[] payload)
			{
				return RequestTransitionAsync(toStateId, payload);
			}
		}
	}
}
