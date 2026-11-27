using HawkNet.Core;
using HawkNet.Core.Client;
using Xunit;

namespace HawkNet.Tests
{
	public class ClientGameStateManagerTests
	{
		/// <summary>Verifies that the server's initial state is entered when the client connects.</summary>
		[Fact]
		public async Task ConnectedEventEntersRegisteredState()
		{
			var dispatcher = new EventDispatcher();
			using var manager = new ClientGameStateManager(dispatcher);
			TestClientState? state = null;
			manager.RegisterState("chat_lobby", () =>
			{
				state = new TestClientState(dispatcher);
				return state;
			});
			await manager.CreateAsync();
			await manager.InitializeAsync();
			byte[] payload = [1, 2, 3];

			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", payload));

			Assert.Equal("chat_lobby", manager.ActiveStateId);
			Assert.Same(state, manager.ActiveState);
			Assert.True(state!.EnterCalled);
			Assert.Equal(payload, state.Payload);
		}

		/// <summary>Verifies that a state change exits the old state and enters the new one.</summary>
		[Fact]
		public async Task GameStateChangeExitsOldStateAndEntersNewState()
		{
			var dispatcher = new EventDispatcher();
			using var manager = new ClientGameStateManager(dispatcher);
			TestClientState? first = null;
			TestClientState? second = null;
			manager.RegisterState("chat_lobby", () =>
			{
				first = new TestClientState(dispatcher);
				return first;
			});
			manager.RegisterState("match", () =>
			{
				second = new TestClientState(dispatcher);
				return second;
			});
			await manager.CreateAsync();
			await manager.InitializeAsync();

			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));
			await dispatcher.DispatchAsync(new ClientGameStateChangeReceivedEvent("match", [9]));

			Assert.True(first!.ExitCalled);
			Assert.True(first.DisposeCalled);
			Assert.Equal("match", manager.ActiveStateId);
			Assert.Same(second, manager.ActiveState);
			Assert.True(second!.EnterCalled);
			Assert.Equal(new byte[] { 9 }, second.Payload);
		}

		/// <summary>Verifies that an unknown state ID leaves the active state in place.</summary>
		[Fact]
		public async Task UnknownStateChangeLeavesActiveStateUnchanged()
		{
			var dispatcher = new EventDispatcher();
			using var manager = new ClientGameStateManager(dispatcher);
			TestClientState? state = null;
			manager.RegisterState("chat_lobby", () =>
			{
				state = new TestClientState(dispatcher);
				return state;
			});
			await manager.CreateAsync();
			await manager.InitializeAsync();
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			await dispatcher.DispatchAsync(new ClientGameStateChangeReceivedEvent("missing", Array.Empty<byte>()));

			Assert.Equal("chat_lobby", manager.ActiveStateId);
			Assert.Same(state, manager.ActiveState);
			Assert.False(state!.ExitCalled);
		}

		/// <summary>Verifies that the manager forwards updates to the active state.</summary>
		[Fact]
		public async Task UpdateUpdatesActiveState()
		{
			var dispatcher = new EventDispatcher();
			using var manager = new ClientGameStateManager(dispatcher);
			TestClientState? state = null;
			manager.RegisterState("chat_lobby", () =>
			{
				state = new TestClientState(dispatcher);
				return state;
			});
			await manager.CreateAsync();
			await manager.InitializeAsync();
			await dispatcher.DispatchAsync(new ClientConnectedEvent(7, "chat_lobby", Array.Empty<byte>()));

			manager.Update(0.1f);

			Assert.Equal(1, state!.UpdateCount);
			Assert.Equal(0.1f, state.LastDeltaTime);
		}

		private sealed class TestClientState : ClientGameState
		{
			public bool EnterCalled { get; private set; }
			public bool ExitCalled { get; private set; }
			public bool DisposeCalled { get; private set; }
			public int UpdateCount { get; private set; }
			public float LastDeltaTime { get; private set; }
			public byte[] Payload { get; private set; } = Array.Empty<byte>();

			/// <summary>Creates a test state attached to the supplied event dispatcher.</summary>
			public TestClientState(IEventDispatcher eventDispatcher)
				: base(eventDispatcher)
			{
			}

			/// <summary>Activates the state with the supplied entry payload.</summary>
			public override void Enter(byte[] payload)
			{
				EnterCalled = true;
				Payload = payload;
			}

			/// <summary>Advances the active state by the elapsed time for this tick.</summary>
			public override void Update(float deltaTime)
			{
				UpdateCount++;
				LastDeltaTime = deltaTime;
			}

			/// <summary>Leaves the current state and releases its active state data.</summary>
			public override void Exit()
			{
				ExitCalled = true;
			}

			/// <summary>Records that the test state was disposed.</summary>
			public override void Dispose()
			{
				DisposeCalled = true;
				base.Dispose();
			}
		}
	}
}
