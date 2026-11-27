/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

namespace HawkNet.Core.Shared
{
	/// <summary>Records a timestamped chat message and its sender.</summary>
	public readonly record struct ChatEntry(
		int PlayerId,
		string DisplayName,
		DateTime TimestampUtc,
		string Message);
}
