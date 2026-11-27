namespace HawkNet.Core.Shared
{
	public sealed record GameStateMessage
	{
		public string MessageId { get; init; } = string.Empty;
		public byte[] Payload { get; init; } = [];
	}

	public static class GameStateMessageProtocol
	{
		private static readonly IPayloadCodec _defaultCodec = new JsonPayloadCodec();

		/// <summary>Serializes the supplied value to a packet payload.</summary>
		public static byte[] Encode(GameStateMessage message)
		{
			return Encode(message, _defaultCodec);
		}

		/// <summary>Serializes the supplied value to a packet payload.</summary>
		public static byte[] Encode(GameStateMessage message, IPayloadCodec codec)
		{
			if(message is null)
			{
				throw new ArgumentNullException(nameof(message));
			}

			HawkNet.Core.Guard.NotNull(codec);
			return codec.Encode(message);
		}

		/// <summary>Reads a game state message from the supplied packet payload.</summary>
		public static GameStateMessage Decode(byte[] payload)
		{
			return Decode(payload, _defaultCodec);
		}

		/// <summary>Reads a game state message from the supplied packet payload.</summary>
		public static GameStateMessage Decode(byte[] payload, IPayloadCodec codec)
		{
			HawkNet.Core.Guard.NotNull(payload);
			HawkNet.Core.Guard.NotNull(codec);
			return codec.Decode<GameStateMessage>(payload);
		}
	}
}
