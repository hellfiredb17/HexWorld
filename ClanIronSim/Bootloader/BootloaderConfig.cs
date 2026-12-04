
namespace ClanIronSim.Bootloader
{
	/// <summary>
	/// Config class in json for order of bootloader.
	/// </summary>
	public class BootloaderConfig
	{
		/// <summary>
		/// Name for this configuration
		/// </summary>
		public string? ConfigName { get; set; }

		/// <summary>
		/// Stages, order matters.
		/// </summary>
		public List<BootloaderStageConfig>? Stages { get; set; }

	} // end class

	/// <summary>
	/// Config for a boot stage.
	/// </summary>
	public class BootloaderStageConfig
	{
		/// <summary>
		/// Identifies the stage to run by its registered name.
		/// </summary>
		public string? StageName { get; set; }

		/// <summary>
		/// Non blocking can run on different thread.
		/// </summary>
		public bool IsNonBlocking { get; set; }

	} // end class

} // end namespace
