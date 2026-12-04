
namespace HawkNet.Backend
{
	/// <summary>
	/// Type of sign in information for backend
	/// </summary>
	public enum SignInType
	{
		Unknown,
		UrlAndKey
	} // end enum

	/// <summary>Interface for backend configs</summary>
	public interface IBackendConfig
	{
		/// <summary>Name of provider</summary>
		string Provider { get; } 

		/// <summary>Sign in type</summary>
		SignInType SignInType { get; }
	}

	/// <summary>Base backend config</summary>
	public sealed record OperatorBackendConfig(string Provider, SignInType SignInType) : IBackendConfig;

	/// <summary>Backend config for Url and Key</summary>
	public sealed record OperatorBackendUrlAndKeyConfig(string Provider, SignInType SignInType, string ProjectUrl, string PublishableKey) : IBackendConfig;

} // end namespaec
