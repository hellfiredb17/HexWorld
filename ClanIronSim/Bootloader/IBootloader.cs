
namespace ClanIronSim.Bootloader
{
	/// <summary>
	/// 
	/// </summary>
	public interface IBootLoaderContext
	{
		/// <summary>
		/// Path to config file to load.
		/// </summary>
		string? ConfigPath { get; }

	} // end interface


	/// <summary>
	/// Interface for bootloader class. This handles running the sequence of boot steps
	/// </summary>
	public interface IBootloader<T> where T : IBootLoaderContext
	{
		/// <summary>
		/// Context data for loader.
		/// </summary>
		T Context { get; }

		/// <summary>
		/// Gets the stages in execution order.
		/// </summary>
		List<IBootStage> Stages { get; }

		/// <summary>
		/// Runs the configured stages with cancellation support. Returns false on a stage failure and propagates configuration errors and cancellation.
		/// </summary>
		Task<bool> RunStagesAsync(CancellationToken cancellationToken = default);

	} // end interface

} // end namespace
