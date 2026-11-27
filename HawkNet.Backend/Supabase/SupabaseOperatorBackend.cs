using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace HawkNet.Backend.Supabase;

public sealed class SupabaseOperatorBackend : IOperatorBackend
{
	private readonly HttpClient _http;
	private readonly Uri _project;
	private readonly string _key;
	private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

	/// <summary>Creates a backend for an HTTPS Supabase project and validates its URL and publishable key.</summary>
	public SupabaseOperatorBackend(HttpClient http, Uri project, string publishableKey)
	{
		if (!project.IsAbsoluteUri || project.Scheme != Uri.UriSchemeHttps ||
			project.PathAndQuery != "/" || project.UserInfo.Length != 0 || project.Fragment.Length != 0)
		{
			throw new ArgumentException("Configure an HTTPS project URL in backend.json.");
		}

		if (!publishableKey.StartsWith("sb_publishable_", StringComparison.Ordinal))
		{
			throw new ArgumentException("Configure a Supabase publishable key in backend.json.");
		}

		_http = http;
		_project = project;
		_key = publishableKey;
	}

	/// <summary>Authenticates the operator with their email and password and returns a session.</summary>
	public async Task<IOperatorSession> SignInAsync(string email, string password, CancellationToken token)
	{
		var credentials = await ExchangeAsync("password", new { email = email.Trim(), password }, token);
		return new Session(this, credentials);
	}

	/// <summary>Creates an operator account and returns a session if the operator can sign in immediately.</summary>
	public async Task<IOperatorSession?> RegisterAsync(string email, string password, CancellationToken token)
	{
		using var request = Request(HttpMethod.Post, "auth/v1/signup");
		request.Content = JsonContent.Create(new { email = email.Trim(), password });
		using var response = await _http.SendAsync(request, token);
		if (!response.IsSuccessStatusCode)
		{
			if (response.StatusCode == HttpStatusCode.TooManyRequests)
			{
				throw new InvalidOperationException("Too many registration attempts. Try again later.");
			}

			if ((int)response.StatusCode is >= 400 and < 500)
			{
				var error = await response.Content.ReadFromJsonAsync<JsonElement>(_json, token);
				string? message = error.TryGetProperty("msg", out var detail) && detail.ValueKind == JsonValueKind.String
					? detail.GetString() : null;
				throw new InvalidOperationException(message ?? "Could not create the account. Check your email and password.");
			}
			response.EnsureSuccessStatusCode();
		}
		var data = await response.Content.ReadFromJsonAsync<JsonElement>(_json, token);
		if (data.TryGetProperty("access_token", out _))
		{
			return new Session(this, ValidateCredentials(data.Deserialize<Credentials>(_json)));
		}

		if (data.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out _))
		{
			return null;
		}

		throw new InvalidDataException("Supabase returned an incomplete registration response.");
	}

	/// <summary>
	/// TODO
	/// </summary>
	/// <returns></returns>
	public Task<bool> RegisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, int maxPlayers, CancellationToken token)
	{
		return Task.FromResult<bool>(false);
	}

	/// <summary>
	/// TODO
	/// </summary>
	/// <returns></returns>
	public Task<bool> UnregisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, CancellationToken token)
	{
		return Task.FromResult<bool>(false);
	}

	private HttpRequestMessage Request(HttpMethod method, string path, string? bearer = null)
	{
		var request = new HttpRequestMessage(method, new Uri(_project, path));
		request.Headers.Add("apikey", _key);
		if (bearer is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
		}

		return request;
	}    

	private async Task<Credentials> ExchangeAsync(string grant, object body, CancellationToken token)
	{
		using var request = Request(HttpMethod.Post, "auth/v1/token?grant_type=" + grant);
		request.Content = JsonContent.Create(body);
		using var response = await _http.SendAsync(request, token);
		if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
		{
			if (grant == "refresh_token")
			{
				throw new OperatorSignInRequiredException();
			}

			throw new InvalidOperationException("Sign-in failed. Check the email, password, and account confirmation.");
		}
		response.EnsureSuccessStatusCode();
		var credentials = await response.Content.ReadFromJsonAsync<Credentials>(_json, token);
		return ValidateCredentials(credentials);
	}

	private static Credentials ValidateCredentials(Credentials? credentials)
	{
		if (credentials is null || string.IsNullOrWhiteSpace(credentials.AccessToken) ||
			string.IsNullOrWhiteSpace(credentials.RefreshToken) || credentials.ExpiresIn <= 0)
		{
			throw new InvalidDataException("Supabase returned an incomplete authentication session.");
		}

		return credentials;
	}

	private sealed class Credentials
	{
		public required string AccessToken { get; init; }
		public required string RefreshToken { get; init; }
		public int ExpiresIn { get; init; }
	}

	/// <summary>Uses the issued credentials to access the operator directory on the supplied backend.</summary>
	private sealed class Session(SupabaseOperatorBackend backend, Credentials initial) : IOperatorSession
	{
		// Refresh tokens rotate. Serialize exchanges and sign-out for this session.
		private readonly SemaphoreSlim _gate = new(1, 1);
		private Credentials? _credentials = initial;
		private DateTimeOffset _expiry = DateTimeOffset.UtcNow.AddSeconds(initial.ExpiresIn);

		/// <summary>Reads all visible directory pages, refreshing credentials if needed. Throws when the operator must sign in again.</summary>
		public async Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				if (_credentials is null)
				{
					throw new OperatorSignInRequiredException();
				}

				if (_expiry <= DateTimeOffset.UtcNow.AddSeconds(30))
				{
					await RefreshAsync(token);
				}

				var rows = new List<RunningInstance>();
				bool retried = false;
				while (true)
				{
					string after = rows.Count == 0 ? "" : $"&id=gt.{rows[^1].Id:D}";
					using var request = backend.Request(HttpMethod.Get,
						"rest/v1/running_operator_instances?select=id,world_id,server_name,host,port,transport,current_players,max_players&order=id&limit=100" + after,
						_credentials!.AccessToken);
					using var page = await backend._http.SendAsync(request, token);
					if (page.StatusCode == HttpStatusCode.Unauthorized)
					{
						if (retried)
						{
							throw new OperatorSignInRequiredException();
						}

						await RefreshAsync(token);
						retried = true;
						continue;
					}
					if (page.StatusCode == HttpStatusCode.NotFound)
					{
						throw new InvalidOperationException("Instance directory unavailable. Apply the operator instances migration to this project.");
					}

					page.EnsureSuccessStatusCode();
					var items = await page.Content.ReadFromJsonAsync<RunningInstance[]>(_json, token)
						?? throw new InvalidDataException("The instance directory returned an invalid response.");
					if (items.Length == 0)
					{
						return rows;
					}

					rows.AddRange(items);
				}
			}
			catch (OperatorSignInRequiredException)
			{
				_credentials = null;
				throw;
			}
			finally { _gate.Release(); }
		}

		private async Task RefreshAsync(CancellationToken token)
		{
			_credentials = await backend.ExchangeAsync("refresh_token", new { refresh_token = _credentials!.RefreshToken }, token);
			_expiry = DateTimeOffset.UtcNow.AddSeconds(_credentials.ExpiresIn);
		}

		/// <summary>Requests sign-out and clears local credentials even if the logout request fails.</summary>
		public async Task SignOutAsync(CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				if (_credentials is null)
				{
					return;
				}

				if (_expiry <= DateTimeOffset.UtcNow.AddSeconds(30))
				{
					await RefreshAsync(token);
				}

				using var request = backend.Request(HttpMethod.Post, "auth/v1/logout?scope=local", _credentials.AccessToken);
				using var response = await backend._http.SendAsync(request, token);
				if (response.StatusCode != HttpStatusCode.Unauthorized)
				{
					response.EnsureSuccessStatusCode();
				}
			}
			finally
			{
				_credentials = null;
				_gate.Release();
			}
		}
	}
} // end class
