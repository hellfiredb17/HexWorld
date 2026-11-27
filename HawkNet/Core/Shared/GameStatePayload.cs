namespace HawkNet.Core.Shared
{
	public interface IGameStatePayloadProvider
	{
		/// <summary>Builds the state entry payload for the specified player.</summary>
		byte[] CreatePayloadForPlayer(int playerId, IPayloadCodec codec);
	}
}
