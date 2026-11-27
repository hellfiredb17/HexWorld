using HawkNet.Core.Shared;
using Xunit;

namespace HawkNet.Tests
{
	public class PayloadCodecTests
	{
		/// <summary>Verifies that the JSON codec round-trips a typed payload.</summary>
		[Fact]
		public void JsonPayloadCodecRoundTripsTypedPayload()
		{
			var codec = new JsonPayloadCodec();
			var message = new GameStateChangeResponse
			{
				GameStateId = "match",
				GameStatePayload = [1, 2, 3]
			};

			byte[] payload = codec.Encode(message);
			var decoded = codec.Decode<GameStateChangeResponse>(payload);

			Assert.Equal(message.GameStateId, decoded.GameStateId);
			Assert.Equal(message.GameStatePayload, decoded.GameStatePayload);
		}

		/// <summary>Verifies that invalid JSON produces a failed decode result.</summary>
		[Fact]
		public void JsonPayloadCodecTryDecodeReturnsFalseForInvalidPayload()
		{
			var codec = new JsonPayloadCodec();

			bool decoded = codec.TryDecode<GameStateChangeResponse>([1, 2, 3], out var value);

			Assert.False(decoded);
			Assert.Null(value);
		}

		/// <summary>Verifies that protocol helpers use the codec supplied by the caller.</summary>
		[Fact]
		public void ProtocolHelpersUseProvidedCodec()
		{
			var codec = new CountingPayloadCodec(new JsonPayloadCodec());
			var response = new HandshakeResponse
			{
				PlayerId = 42,
				ReconnectToken = [9, 8, 7],
				Runtime = new ClientRuntimeManifest
				{
					Services = ["chat_service"],
					GameStates = ["lobby"],
					ServiceModules =
					[
						new RuntimeModuleRequirement
						{
							Id = "chat_service",
							Version = "1",
							Required = true
						}
					],
					GameStateModules =
					[
						new RuntimeModuleRequirement
						{
							Id = "lobby",
							Version = "1",
							Required = true
						}
					],
					InitialGameStateId = "lobby",
					InitialGameStatePayload = [1]
				}
			};

			byte[] payload = HandshakeProtocol.EncodeResponse(response, codec);
			var decoded = HandshakeProtocol.DecodeResponse(payload, codec);

			Assert.Equal(1, codec.EncodeCount);
			Assert.Equal(1, codec.DecodeCount);
			Assert.Equal(response.PlayerId, decoded.PlayerId);
			Assert.Equal(response.ReconnectToken, decoded.ReconnectToken);
			Assert.Equal(response.Runtime.ManifestVersion, decoded.Runtime.ManifestVersion);
			Assert.Equal(response.Runtime.ProtocolVersion, decoded.Runtime.ProtocolVersion);
			Assert.Equal(response.Runtime.Services, decoded.Runtime.Services);
			Assert.Equal(response.Runtime.GameStates, decoded.Runtime.GameStates);
			Assert.Equal(response.Runtime.ServiceModules, decoded.Runtime.ServiceModules);
			Assert.Equal(response.Runtime.GameStateModules, decoded.Runtime.GameStateModules);
			Assert.Equal(response.Runtime.InitialGameStateId, decoded.Runtime.InitialGameStateId);
			Assert.Equal(response.Runtime.InitialGameStatePayload, decoded.Runtime.InitialGameStatePayload);
		}

		private sealed class CountingPayloadCodec : IPayloadCodec
		{
			private readonly IPayloadCodec _inner;

			public int EncodeCount { get; private set; }
			public int DecodeCount { get; private set; }

			/// <summary>Wraps the payload codec so tests can count encode and decode calls.</summary>
			public CountingPayloadCodec(IPayloadCodec inner)
			{
				_inner = inner;
			}

			/// <summary>Encodes the value with the wrapped codec and increments the encode count.</summary>
			public byte[] Encode<T>(T value)
			{
				EncodeCount++;
				return _inner.Encode(value);
			}

			/// <summary>Decodes the payload with the wrapped codec and increments the decode count.</summary>
			public T Decode<T>(byte[] payload)
			{
				DecodeCount++;
				return _inner.Decode<T>(payload);
			}

			/// <summary>Attempts to deserialize the payload and returns true on success.</summary>
			public bool TryDecode<T>(byte[] payload, out T value)
			{
				return _inner.TryDecode(payload, out value);
			}
		}
	}
}
