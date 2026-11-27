using System.Net;
using System.Text.Json;
using HawkNet.Core;
using HawkNet.Core.Server;
using HawkNet.Core.Shared;
using HawkNet.Game.GameState.Lobby;
using HawkNet.Game.GameState.Match;
using Xunit;

namespace HawkNet.Tests
{
	public class ServerModuleConfigTests
	{
		/// <summary>Verifies that the default server configuration starts in the chat lobby.</summary>
		[Fact]
		public async Task DefaultConfigBootsAndEntersChatLobby()
		{
			string configPath = CreateTempConfig(GetAvailablePort());
			var host = HawkNetServer.Create(configPath);

			try
			{
				await host.BeginAsync();

				Assert.Equal("chat_lobby", host.ActiveGameStateId);
				Assert.IsType<ChatLobbyState>(host.ActiveGameState);
			}
			finally
			{
				await host.StopAsync();
				File.Delete(configPath);
			}
		}

		/// <summary>Verifies that invalid module configuration reports a startup error.</summary>
		[Theory]
		[InlineData(new[] { "player_identity" }, new string[0], "", "core")]
		[InlineData(new[] { "core", "missing" }, new string[0], "", "Unknown service module 'missing'")]
		[InlineData(new[] { "core", "core" }, new string[0], "", "Duplicate service module 'core'")]
		[InlineData(new[] { "core", "chat_service" }, new string[0], "", "requires service module 'player_identity'")]
		[InlineData(new[] { "core", "chat_lobby" }, new string[0], "", "game-state module")]
		[InlineData(new[] { "core" }, new[] { "missing" }, "", "Unknown game-state module 'missing'")]
		[InlineData(new[] { "core" }, new[] { "chat_lobby", "chat_lobby" }, "", "Duplicate game-state module 'chat_lobby'")]
		[InlineData(new[] { "core" }, new[] { "chat_lobby" }, "chat_lobby", "requires module 'player_identity'")]
		[InlineData(new[] { "core" }, new[] { "chat_service" }, "", "service module")]
		[InlineData(new[] { "core" }, new string[0], "chat_lobby", "not provided")]
		public void CreateInvalidModuleConfigFailsClearly(
			string[] serviceModules,
			string[] gameStateModules,
			string initialStateId,
			string expectedMessage)
		{
			string configPath = CreateTempConfig(
				GetAvailablePort(),
				serviceModules,
				gameStateModules,
				initialStateId);

			try
			{
				var exception = Assert.Throws<InvalidOperationException>(() => HawkNetServer.Create(configPath));

				Assert.Contains(expectedMessage, exception.Message);
			}
			finally
			{
				File.Delete(configPath);
			}
		}

		/// <summary>Verifies that a configured custom service module registers its service.</summary>
		[Fact]
		public void CreateCustomServiceModuleFromConfigRegistersService()
		{
			string configPath = CreateTempConfig(
				GetAvailablePort(),
				["core", "custom_service"],
				[],
				string.Empty);
			var host = HawkNetServer.Create(configPath, builder =>
			{
				builder.RegisterServiceModule(
					"custom_service",
					() => new CustomServiceModule(),
					[typeof(CustomService)],
					"core");
			});

			try
			{
				var service = host.Services.Get<CustomService>();

				Assert.Equal("custom-service", service.Name);
			}
			finally
			{
				File.Delete(configPath);
			}
		}

		/// <summary>Verifies that a configured custom game state module registers its state.</summary>
		[Fact]
		public async Task BeginAsyncCustomGameStateModuleFromConfigRegistersState()
		{
			string configPath = CreateTempConfig(
				GetAvailablePort(),
				["core"],
				["custom_state"],
				"custom_state");
			var host = HawkNetServer.Create(configPath, builder =>
			{
				builder.RegisterGameStateModule(
					"custom_state",
					() => new CustomGameStateModule(),
					["custom_state"],
					"core");
			});

			try
			{
				await host.BeginAsync();

				Assert.Equal("custom_state", host.ActiveGameStateId);
				Assert.IsType<CustomState>(host.ActiveGameState);
			}
			finally
			{
				await host.StopAsync();
				File.Delete(configPath);
			}
		}

		/// <summary>Verifies that the configured built-in match module registers the match state.</summary>
		[Fact]
		public async Task BeginAsyncBuiltInMatchModuleFromConfigRegistersMatchState()
		{
			string configPath = CreateTempConfig(
				GetAvailablePort(),
				gameStateModules: ["match"],
				initialStateId: "match");
			var host = HawkNetServer.Create(configPath);

			try
			{
				await host.BeginAsync();

				var state = Assert.IsType<MatchState>(host.ActiveGameState);
				Assert.Equal("match", host.ActiveGameStateId);
				Assert.Equal("base", state.VariantId);
			}
			finally
			{
				await host.StopAsync();
				File.Delete(configPath);
			}
		}

		/// <summary>Verifies that the lobby payload uses the replacement service implementation.</summary>
		[Fact]
		public async Task ReplaceServiceFlowsIntoChatLobbyPayload()
		{
			string configPath = CreateTempConfig(GetAvailablePort());
			var host = HawkNetServer.Create(configPath, builder =>
			{
				builder.ReplaceService<IPlayerIdentityService>(new CustomIdentityService());
			});

			try
			{
				await host.BeginAsync();
				var state = Assert.IsType<ChatLobbyState>(host.ActiveGameState);

				byte[] payloadBytes = state.CreatePayloadForPlayer(12, host.Services.Get<IPayloadCodec>());
				var payload = host.Services.Get<IPayloadCodec>().Decode<ChatLobbyPayload>(payloadBytes);

				var player = Assert.Single(payload.Players);
				Assert.Equal(12, player.PlayerId);
				Assert.Equal("Custom 12", player.DisplayName);
			}
			finally
			{
				await host.StopAsync();
				File.Delete(configPath);
			}
		}

		private static int GetAvailablePort()
		{
			var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
			listener.Start();
			int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
			listener.Stop();
			return port;
		}

		private static string CreateTempConfig(
			int port,
			string[]? serviceModules = null,
			string[]? gameStateModules = null,
			string initialStateId = "chat_lobby")
		{
			string path = Path.Combine(Path.GetTempPath(), $"hawknet-module-config-{Guid.NewGuid():N}.json");
			var config = new GameHostConfig
			{
				Server = new ServerSettings
				{
					Host = IPAddress.Loopback.ToString(),
					Port = port,
					LogLevel = "Error"
				},
				GameMode = new GameModeSettings
				{
					InitialStateId = initialStateId,
					States = string.IsNullOrWhiteSpace(initialStateId)
						? []
						:
						[
							new GameModeStateSettings
							{
								Id = initialStateId
							}
						]
				},
				Modules = new ModuleSettings
				{
					Services = serviceModules ??
					[
						"core",
						"player_identity",
						"diagnostics",
						"chat_service"
					],
					GameStates = gameStateModules ??
					[
						"chat_lobby"
					]
				}
			};

			File.WriteAllText(path, JsonSerializer.Serialize(config));
			return path;
		}

		/// <summary>Identifies the service instance installed by a test module.</summary>
		private sealed record CustomService(string Name);

		private sealed class CustomServiceModule : IHawkNetServerModule
		{
			/// <summary>Registers the module's contributions with the supplied builder.</summary>
			public void Configure(IHawkNetServerBuilder builder)
			{
				builder.AddService(new CustomService("custom-service"));
			}
		}

		private sealed class CustomGameStateModule : IHawkNetServerModule
		{
			/// <summary>Registers the module's contributions with the supplied builder.</summary>
			public void Configure(IHawkNetServerBuilder builder)
			{
				builder.AddGameState("custom_state", context => new CustomState(context.Events));
			}
		}

		private sealed class CustomState : GameState
		{
			/// <summary>Creates a test state attached to the supplied event dispatcher.</summary>
			public CustomState(IEventDispatcher eventDispatcher)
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
		}

		private sealed class CustomIdentityService : IPlayerIdentityService
		{
			/// <summary>Returns the player's identity, creating a default identity if needed.</summary>
			public PlayerIdentity GetOrCreateIdentity(int playerId)
			{
				var now = DateTime.UtcNow;
				return new PlayerIdentity(playerId, GetDisplayName(playerId), now, now);
			}

			/// <summary>Returns the display name for the specified player.</summary>
			public string GetDisplayName(int playerId)
			{
				return $"Custom {playerId}";
			}

			/// <summary>Attempts to update the player's display name and return the resulting identity.</summary>
			public bool TrySetDisplayName(int playerId, string displayName, out PlayerIdentity identity)
			{
				identity = GetOrCreateIdentity(playerId);
				return true;
			}

			/// <summary>Looks up the identity associated with the player ID.</summary>
			public bool TryGetIdentity(int playerId, out PlayerIdentity identity)
			{
				identity = GetOrCreateIdentity(playerId);
				return true;
			}
		}
	}
}
