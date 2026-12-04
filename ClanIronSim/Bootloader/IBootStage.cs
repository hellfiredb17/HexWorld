
namespace ClanIronSim.Bootloader
{
	/// <summary>
	/// Interface for context data
	/// </summary>
	public interface IBootStageContext
	{
		/// <summary>
		/// Stage name, uses as id
		/// </summary>
		public string? StageName { get; }

	} // end interface

	/// <summary>
	/// A boot stage that can be run by the bootloader.
	/// </summary>
	public interface IBootStage
	{
		/// <summary>
		/// Runs the boot stage with cancellation support and returns its result.
		/// </summary>
		public Task<BootStageResponse> RunStageAsync(CancellationToken cancellationToken = default);
	}

	/// <summary>
	/// A boot stage that exposes a strongly typed context.
	/// </summary>
	public interface IBootStage<T> : IBootStage where T : IBootStageContext
	{
		/// <summary>
		/// Gets the context used to run this stage.
		/// </summary>
		public T Context { get; }
	}

} // end namespace
