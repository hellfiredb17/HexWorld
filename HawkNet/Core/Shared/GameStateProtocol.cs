/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

namespace HawkNet.Core.Shared
{
	public sealed record GameStateChangeResponse
	{
		public string GameStateId { get; init; } = string.Empty;
		public byte[] GameStatePayload { get; init; } = Array.Empty<byte>();
	}

	public static class GameStateProtocol
	{
		private static readonly IPayloadCodec _defaultCodec = new JsonPayloadCodec();

		/// <summary>Encodes a game state change for transmission.</summary>
		public static byte[] EncodeChange(GameStateChangeResponse message)
		{
			return EncodeChange(message, _defaultCodec);
		}

		/// <summary>Encodes a game state change for transmission.</summary>
		public static byte[] EncodeChange(GameStateChangeResponse message, IPayloadCodec codec)
		{
			if(message is null)
			{
				throw new ArgumentNullException(nameof(message));
			}

			HawkNet.Core.Guard.NotNull(codec);
			return codec.Encode(message);
		}

		/// <summary>Reads a game state change from its packet payload.</summary>
		public static GameStateChangeResponse DecodeChange(byte[] payload)
		{
			return DecodeChange(payload, _defaultCodec);
		}

		/// <summary>Reads a game state change from its packet payload.</summary>
		public static GameStateChangeResponse DecodeChange(byte[] payload, IPayloadCodec codec)
		{
			if(payload is null)
			{
				throw new ArgumentNullException(nameof(payload));
			}

			HawkNet.Core.Guard.NotNull(codec);
			return codec.Decode<GameStateChangeResponse>(payload);
		}
	}
}
