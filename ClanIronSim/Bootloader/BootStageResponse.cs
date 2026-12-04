
namespace ClanIronSim.Bootloader
{
	/// <summary>
	/// Response from a bootable stage. If issue will have an error string.
	/// </summary>

	public class BootStageResponse
	{
		/// <summary>
		/// Was this a sucess
		/// </summary>
		public bool Success;

		/// <summary>
		/// Error string for what went wrong
		/// </summary>
		public string? ErrorStr;

	} // end class

} // end namespace
