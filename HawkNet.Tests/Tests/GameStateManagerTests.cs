using HawkNet.Core.Shared;
using HawkNet.Core.Server;
using Xunit;

namespace HawkNet.Tests
{
	public class GameStateManagerTests
	{
		/// <summary>Verifies that the manager starts in the configured initial state.</summary>
		[Fact]
		public void StartEntersConfiguredInitialState()
		{
			var manager = new GameStateManager(CreateSettings("lobby"));
			var state = new TestState();
			manager.RegisterState("lobby", () => state);

			manager.Start();

			Assert.Same(state, manager.ActiveGameState);
			Assert.Equal("lobby", manager.ActiveStateId);
			Assert.True(state.EnterCalled);
			Assert.Empty(state.EnterPayload);
		}

		/// <summary>Verifies that startup rejects a missing initial state configuration.</summary>
		[Fact]
		public void StartFailsWhenInitialStateIsMissingFromConfig()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "missing",
				States =
				[
					new GameModeStateSettings
					{
						Id = "lobby"
					}
				]
			});
			manager.RegisterState("missing", () => new TestState());

			Assert.Throws<InvalidOperationException>(() => manager.Start());
		}

		/// <summary>Verifies that startup rejects an initial state without a registered factory.</summary>
		[Fact]
		public void StartFailsWhenInitialStateHasNoRegisteredFactory()
		{
			var manager = new GameStateManager(CreateSettings("lobby"));

			Assert.Throws<InvalidOperationException>(() => manager.Start());
		}

		/// <summary>Verifies that startup rejects duplicate state IDs.</summary>
		[Fact]
		public void StartFailsWhenStateIdsAreDuplicated()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "lobby",
				States =
				[
					new GameModeStateSettings { Id = "lobby" },
					new GameModeStateSettings { Id = "LOBBY" }
				]
			});
			manager.RegisterState("lobby", () => new TestState());

			Assert.Throws<InvalidOperationException>(() => manager.Start());
		}

		/// <summary>Verifies that state registration rejects a duplicate factory key.</summary>
		[Fact]
		public void RegisterStateFailsWhenFactoryKeyIsDuplicated()
		{
			var manager = new GameStateManager(CreateSettings("lobby"));
			manager.RegisterState("lobby", () => new TestState());

			Assert.Throws<InvalidOperationException>(() => manager.RegisterState("LOBBY", () => new TestState()));
		}

		/// <summary>Verifies that a transition exits and disposes the old state before entering its target.</summary>
		[Fact]
		public void TryTransitionToExitsDisposesOldStateAndEntersTargetState()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "lobby",
				States =
				[
					new GameModeStateSettings
					{
						Id = "lobby",
						Transitions = ["match"]
					},
					new GameModeStateSettings
					{
						Id = "match"
					}
				]
			});
			var lobby = new TestState();
			var match = new TestState();
			manager.RegisterState("lobby", () => lobby);
			manager.RegisterState("match", () => match);
			manager.Start();

			byte[] payload = [1, 2, 3];
			bool transitioned = manager.TryTransitionTo("match", payload);

			Assert.True(transitioned);
			Assert.True(lobby.ExitCalled);
			Assert.True(lobby.DisposeCalled);
			Assert.True(match.EnterCalled);
			Assert.Equal(payload, match.EnterPayload);
			Assert.Same(match, manager.ActiveGameState);
			Assert.Equal("match", manager.ActiveStateId);
		}

		/// <summary>Verifies that a missing transition preserves the active state.</summary>
		[Fact]
		public void TryTransitionToMissingTransitionLeavesActiveStateUnchanged()
		{
			var manager = new GameStateManager(CreateSettings("lobby"));
			var lobby = new TestState();
			manager.RegisterState("lobby", () => lobby);
			manager.Start();

			bool transitioned = manager.TryTransitionTo("missing");

			Assert.False(transitioned);
			Assert.False(lobby.ExitCalled);
			Assert.False(lobby.DisposeCalled);
			Assert.Same(lobby, manager.ActiveGameState);
		}

		/// <summary>Verifies that an unregistered target preserves the active state.</summary>
		[Fact]
		public void TryTransitionToUnregisteredTargetLeavesActiveStateUnchanged()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "lobby",
				States =
				[
					new GameModeStateSettings
					{
						Id = "lobby",
						Transitions = ["match"]
					},
					new GameModeStateSettings
					{
						Id = "match"
					}
				]
			});
			var lobby = new TestState();
			manager.RegisterState("lobby", () => lobby);
			manager.Start();

			bool transitioned = manager.TryTransitionTo("match");

			Assert.False(transitioned);
			Assert.False(lobby.ExitCalled);
			Assert.False(lobby.DisposeCalled);
			Assert.Same(lobby, manager.ActiveGameState);
		}

		/// <summary>Verifies that a target absent from the configuration preserves the active state.</summary>
		[Fact]
		public void TryTransitionToTargetMissingFromConfigLeavesActiveStateUnchanged()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "lobby",
				States =
				[
					new GameModeStateSettings
					{
						Id = "lobby",
						Transitions = ["match"]
					}
				]
			});
			var lobby = new TestState();
			manager.RegisterState("lobby", () => lobby);
			manager.RegisterState("match", () => new TestState());
			manager.Start();

			bool transitioned = manager.TryTransitionTo("match");

			Assert.False(transitioned);
			Assert.False(lobby.ExitCalled);
			Assert.False(lobby.DisposeCalled);
			Assert.Same(lobby, manager.ActiveGameState);
		}

		/// <summary>Verifies that only the current state receives the update.</summary>
		[Fact]
		public void UpdateUpdatesOnlyCurrentActiveState()
		{
			var manager = new GameStateManager(new GameModeSettings
			{
				InitialStateId = "lobby",
				States =
				[
					new GameModeStateSettings
					{
						Id = "lobby",
						Transitions = ["match"]
					},
					new GameModeStateSettings
					{
						Id = "match"
					}
				]
			});
			var lobby = new TestState();
			var match = new TestState();
			manager.RegisterState("lobby", () => lobby);
			manager.RegisterState("match", () => match);
			manager.Start();

			manager.Update(0.1f);
			manager.TryTransitionTo("match");
			manager.Update(0.2f);

			Assert.Equal(1, lobby.UpdateCount);
			Assert.Equal(0.1f, lobby.LastDeltaTime);
			Assert.Equal(1, match.UpdateCount);
			Assert.Equal(0.2f, match.LastDeltaTime);
		}

		private static GameModeSettings CreateSettings(string initialStateId)
		{
			return new GameModeSettings
			{
				InitialStateId = initialStateId,
				States =
				[
					new GameModeStateSettings
					{
						Id = initialStateId
					}
				]
			};
		}

		private sealed class TestState : IGameState
		{
			public bool EnterCalled { get; private set; }
			public bool ExitCalled { get; private set; }
			public bool DisposeCalled { get; private set; }
			public int UpdateCount { get; private set; }
			public float LastDeltaTime { get; private set; }
			public byte[] EnterPayload { get; private set; } = Array.Empty<byte>();

			/// <summary>Activates the state with the supplied entry payload.</summary>
			public void Enter(byte[] transitionPayload)
			{
				EnterCalled = true;
				EnterPayload = transitionPayload;
			}

			/// <summary>Advances the active state by the elapsed time for this tick.</summary>
			public void Update(float deltaTime)
			{
				LastDeltaTime = deltaTime;
				UpdateCount++;
			}

			/// <summary>Leaves the current state and releases its active state data.</summary>
			public void Exit()
			{
				ExitCalled = true;
			}

			/// <summary>Completes the simulated packet send immediately.</summary>
			public Task SendMessageAsync(int id, PacketType packetType, byte[] payload, CancellationToken token = default)
			{
				return Task.CompletedTask;
			}

			/// <summary>Completes the simulated packet send immediately.</summary>
			public Task BroadcastAsync(PacketType packetType, byte[] payload, CancellationToken token = default)
			{
				return Task.CompletedTask;
			}

			/// <summary>Records that the test state was disposed.</summary>
			public void Dispose()
			{
				DisposeCalled = true;
			}
		}
	}
}
