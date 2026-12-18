using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace HawkNet.Backend.Supabase;

public sealed partial class OperatorUrlAndKeyBackend : IOperatorBackend
{
	private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
	private readonly HttpClient _http;
	private readonly Uri _project;
	private readonly string _key;
	private Session? _activeSession;

	/// <summary>Creates a backend for an HTTPS Supabase project and validates its URL and publishable key.</summary>
	public OperatorUrlAndKeyBackend(HttpClient http, Uri project, string publishableKey)
	{
		ValidateSettings(project, publishableKey);
		_http = http;
		_project = project;
		_key = publishableKey;
	}

	internal static void ValidateSettings(Uri project, string publishableKey)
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
	}

	/// <summary>Authenticates the operator with their email and password and returns a session.</summary>
	public async Task<IOperatorSession> SignInAsync(string email, string password, CancellationToken token)
	{
		var credentials = await ExchangeAsync("password", new { email = email.Trim(), password }, token);
		return Activate(credentials);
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
				throw new SupabaseAccountRejectedException("Too many registration attempts. Try again later.");
			}

			if ((int)response.StatusCode is >= 400 and < 500)
			{
				var error = await response.Content.ReadFromJsonAsync<JsonElement>(_json, token);
				string? message = error.TryGetProperty("msg", out var detail) && detail.ValueKind == JsonValueKind.String
					? detail.GetString() : null;
				throw new SupabaseAccountRejectedException(message ?? "Could not create the account. Check your email and password.");
			}
			response.EnsureSuccessStatusCode();
		}
		var data = await response.Content.ReadFromJsonAsync<JsonElement>(_json, token);
		if (data.TryGetProperty("access_token", out _))
		{
			return Activate(ValidateCredentials(data.Deserialize<Credentials>(_json)));
		}

		if (data.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out _))
		{
			return null;
		}

		throw new InvalidDataException("Supabase returned an incomplete registration response.");
	}

	/// <summary>Publishes the ready game under the current operator's identity.</summary>
	public Task<ResponseStatus> RegisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, int maxPlayers, CancellationToken token)
	{
		return ChangeInstanceAsync(InstanceOperation.Register, new(worldId, serverName, host, port, transport), maxPlayers, token);
	}

	/// <summary>Deletes the matching operator-owned game row and reports whether it was removed.</summary>
	public Task<ResponseStatus> UnregisterInstanceAsync(string worldId, string serverName, string host, int port, string transport, CancellationToken token)
	{
		return ChangeInstanceAsync(InstanceOperation.Unregister, new(worldId, serverName, host, port, transport), 0, token);
	}

	/// <summary>Updates the heartbeat and occupied slots for this registration.</summary>
	public Task<ResponseStatus> HeartbeatInstanceAsync(GameInstanceKey instance, int currentPlayers, CancellationToken token)
	{
		return ChangeInstanceAsync(InstanceOperation.Heartbeat, instance, currentPlayers, token);
	}

	internal async Task<RecoveryRequestResult> RequestRecoveryEmailAsync(string email, CancellationToken token)
	{
		using var request = Request(HttpMethod.Post, "auth/v1/recover");
		request.Content = JsonContent.Create(new { email = email.Trim() });
		using var response = await _http.SendAsync(request, token);
		if (response.StatusCode == HttpStatusCode.TooManyRequests)
		{
			return new RecoveryRequestResult.Rejected("Too many requests. Try again later.");
		}

		response.EnsureSuccessStatusCode();
		return new RecoveryRequestResult.Accepted();
	}

	private Session Activate(Credentials credentials)
	{
		var session = new Session(this, credentials);
		Volatile.Write(ref _activeSession, session);
		return session;
	}

	private Task<ResponseStatus> ChangeInstanceAsync(InstanceOperation operation, GameInstanceKey key, int count, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var session = Volatile.Read(ref _activeSession);
		if (session is null)
		{
			return Task.FromResult(new ResponseStatus(false, "Sign in before changing the instance directory."));
		}
		if (string.IsNullOrWhiteSpace(key.WorldId) || string.IsNullOrWhiteSpace(key.ServerName) ||
			string.IsNullOrWhiteSpace(key.Host) || key.Port is < 1 or > 65535 ||
			!(string.Equals(key.Transport, "tcp", StringComparison.OrdinalIgnoreCase) ||
			  string.Equals(key.Transport, "udp", StringComparison.OrdinalIgnoreCase)))
		{
			return Task.FromResult(new ResponseStatus(false, "Provide a world, server name, host, port, and TCP or UDP transport."));
		}
		if (count < 0 || (operation == InstanceOperation.Register && count == 0))
		{
			return Task.FromResult(new ResponseStatus(false, "Invalid player count or capacity."));
		}
		return session.ChangeInstanceAsync(operation, key with { Transport = key.Transport.ToLowerInvariant() }, count, token);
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

			throw new SupabaseAccountRejectedException("Sign-in failed. Check the email, password, and account confirmation.");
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
		public AccountIdentity? User { get; init; }
	}

	private sealed class AccountIdentity
	{
		public Guid Id { get; init; }
	}

	private enum InstanceOperation { Register, Unregister, Heartbeat }

	/// <summary>Uses the issued credentials to access the operator directory on the supplied backend.</summary>
	private sealed class Session(OperatorUrlAndKeyBackend backend, Credentials initial) : IHostedGameSession, IGameTicketSession, IOperatorSessionHealth, IGameCapacitySession, IJoinableGameDirectory, IGameRegistrationSession
	{
		// Refresh tokens rotate. Serialize exchanges and sign-out for this session.
		private readonly SemaphoreSlim _gate = new(1, 1);
		private readonly Dictionary<GameInstanceKey, Registration> _registrations = new();
		private Credentials? _credentials = initial;
		private DateTimeOffset _expiry = DateTimeOffset.UtcNow.AddSeconds(initial.ExpiresIn);

		public Guid OwnerId { get; } = initial.User?.Id ?? Guid.Empty;
		public bool RequiresSignIn => Volatile.Read(ref _credentials) is null;

		/// <inheritdoc/>
		public async Task<Guid> IssueGameTicketAsync(Guid instanceId, CancellationToken token)
		{
			return await TicketAsync("issue_game_ticket", new { p_instance_id = instanceId }, token)
				?? throw new InvalidOperationException("This game is unavailable. Refresh the game list.");
		}

		/// <inheritdoc/>
		public Task<Guid?> ConsumeGameTicketAsync(Guid instanceId, Guid ticket, CancellationToken token) =>
			TicketAsync("consume_game_ticket", new { p_instance_id = instanceId, p_ticket = ticket }, token);

		private async Task<Guid?> TicketAsync(string rpc, object body, CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				using var response = await SendAuthorizedAsync(HttpMethod.Post, "rest/v1/rpc/" + rpc, body, token);
				response.EnsureSuccessStatusCode();
				return await response.Content.ReadFromJsonAsync<Guid?>(_json, token);
			}
			finally
			{
				_gate.Release();
			}
		}

		/// <inheritdoc/>
		public Task<ResponseStatus> RegisterAsync(Guid instanceId, GameInstanceKey key, int capacity, CancellationToken token) =>
			ChangeInstanceAsync(InstanceOperation.Register, key, capacity, token, instanceId);

		/// <inheritdoc/>
		public Task<ResponseStatus> HeartbeatAsync(Guid instanceId, GameInstanceKey key, int players, CancellationToken token) =>
			ChangeInstanceAsync(InstanceOperation.Heartbeat, key, players, token, instanceId);

		/// <inheritdoc/>
		public Task<ResponseStatus> UnregisterAsync(Guid instanceId, GameInstanceKey key, CancellationToken token) =>
			ChangeInstanceAsync(InstanceOperation.Unregister, key, 0, token, instanceId);

		/// <summary>Reads all visible directory pages, refreshing credentials if needed. Throws when the operator must sign in again.</summary>
		public async Task<IReadOnlyList<RunningInstance>> ListRunningInstancesAsync(CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				var rows = new List<RunningInstance>();
				while (true)
				{
					string after = rows.Count == 0 ? "" : $"&id=gt.{rows[^1].Id:D}";
					string path = "rest/v1/running_operator_instances?select=id,world_id,server_name,host,port,transport,current_players,max_players&order=id&limit=100" + after;
					using var page = await SendAuthorizedAsync(HttpMethod.Get, path, null, token);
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
				_registrations.Clear();
				Interlocked.CompareExchange(ref backend._activeSession, null, this);
				_gate.Release();
			}
		}

		/// <summary>Includes the authenticated player's reserved games.</summary>
		public async Task<IReadOnlyList<JoinableGame>> ListJoinableGamesAsync(CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				return await ReadGamesAsync(path => SendAuthorizedAsync(HttpMethod.Get, path, null, token), token);
			}
			finally
			{
				_gate.Release();
			}
		}

		/// <inheritdoc/>
		public async Task<int> RegisterPlayersAsync(Guid instanceId, Guid[] players, CancellationToken token)
		{
			await _gate.WaitAsync(token);
			try
			{
				using var response = await SendAuthorizedAsync(HttpMethod.Post, "rest/v1/rpc/register_game_players",
					new { p_instance_id = instanceId, p_players = players }, token);
				response.EnsureSuccessStatusCode();
				return await response.Content.ReadFromJsonAsync<int>(_json, token);
			}
			catch (OperatorSignInRequiredException)
			{
				_credentials = null;
				throw;
			}
			finally
			{
				_gate.Release();
			}
		}

		/// <summary>Reports connected and reserved accounts in one heartbeat.</summary>
		public Task<ResponseStatus> PublishCapacityAsync(Guid id, GameInstanceKey key, int connected, Guid[] accounts, CancellationToken token) =>
			ChangeInstanceAsync(InstanceOperation.Heartbeat, key, connected, token, id, accounts);

		internal async Task<ResponseStatus> ChangeInstanceAsync(InstanceOperation operation, GameInstanceKey key, int count, CancellationToken token, Guid? instanceId = null, Guid[]? accounts = null)
		{
			await _gate.WaitAsync(token);
			try
			{
				if (_credentials is null || !ReferenceEquals(Volatile.Read(ref backend._activeSession), this))
				{
					throw new OperatorSignInRequiredException();
				}
				_registrations.TryGetValue(key, out var launch);
				if (instanceId.HasValue)
				{
					launch = new Registration(instanceId.Value, false);
				}
				else if (operation == InstanceOperation.Register && (launch is null || launch.Closed))
				{
					launch = new Registration(Guid.NewGuid(), false);
					_registrations[key] = launch;
				}
				if (operation == InstanceOperation.Heartbeat && (launch is null || launch.Closed))
				{
					return new(false, "This session has no registration for that game.");
				}
				var (rpc, body, noChange) = BuildMutation(operation, key, launch?.Id, count);
				if (accounts is not null)
				{
					rpc = "publish_game_capacity";
					body = new { p_instance_id = instanceId, p_connected = count, p_accounts = accounts };
				}
				using var response = await SendAuthorizedAsync(HttpMethod.Post, "rest/v1/rpc/" + rpc, body, token);
				if (!response.IsSuccessStatusCode)
				{
					return new(false, $"Directory request {rpc} failed (HTTP {(int)response.StatusCode}).");
				}
				bool changed = await response.Content.ReadFromJsonAsync<bool>(_json, token);
				if (!changed && operation == InstanceOperation.Unregister && instanceId is Guid hostedId)
				{
					// A previous delete may have committed before its response was lost.
					string path = $"rest/v1/game_sessions?select=id&id=eq.{hostedId:D}";
					using var check = await SendAuthorizedAsync(HttpMethod.Get, path, null, token);
					check.EnsureSuccessStatusCode();
					var rows = await check.Content.ReadFromJsonAsync<JsonElement[]>(_json, token);
					changed = rows is { Length: 0 };
				}
				if (!instanceId.HasValue && operation == InstanceOperation.Unregister && launch is not null)
				{
					// Retain the old ID so a delayed duplicate close cannot delete a newer launch.
					_registrations[key] = launch with { Closed = true };
				}
				return new(changed, changed ? string.Empty : noChange);
			}
			catch (OperatorSignInRequiredException ex)
			{
				_credentials = null;
				if (instanceId.HasValue)
				{
					throw;
				}
				return new(false, ex.Message);
			}
			catch (OperationCanceledException) when (!token.IsCancellationRequested)
			{
				return new(false, "The instance directory request timed out.");
			}
			catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException)
			{
				return new(false, $"Instance directory request failed: {ex.Message}");
			}
			finally
			{
				_gate.Release();
			}
		}

		private static (string Rpc, object Body, string NoChange) BuildMutation(InstanceOperation operation, GameInstanceKey key, Guid? id, int count)
		{
			if (operation == InstanceOperation.Heartbeat)
			{
				return ("heartbeat_game_instance", new { p_instance_id = id, p_current_players = count }, "The registered instance is no longer open.");
			}
			var body = new Dictionary<string, object?>
			{
				["p_instance_id"] = id,
				["p_world_id"] = key.WorldId, ["p_server_name"] = key.ServerName,
				["p_host"] = key.Host, ["p_port"] = key.Port, ["p_transport"] = key.Transport
			};
			if (operation == InstanceOperation.Register)
			{
				body["p_max_players"] = count;
				return ("register_game_instance", body, "A live instance already has this identity.");
			}
			return ("unregister_game_instance", body, "No matching instance was removed.");
		}

		private async Task RefreshAsync(CancellationToken token)
		{
			var renewed = await backend.ExchangeAsync("refresh_token", new { refresh_token = _credentials!.RefreshToken }, token);
			if (OwnerId != Guid.Empty && renewed.User?.Id != OwnerId)
			{
				_credentials = null;
				throw new OperatorSignInRequiredException();
			}
			_credentials = renewed;
			_expiry = DateTimeOffset.UtcNow.AddSeconds(_credentials.ExpiresIn);
		}

		private async Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string path, object? body, CancellationToken token)
		{
			if (_credentials is null)
			{
				throw new OperatorSignInRequiredException();
			}
			if (_expiry <= DateTimeOffset.UtcNow.AddSeconds(30))
			{
				await RefreshAsync(token);
			}
			for (int attempt = 0; attempt < 2; attempt++)
			{
				using var request = backend.Request(method, path, _credentials.AccessToken);
				if (body is not null)
				{
					request.Content = JsonContent.Create(body);
				}
				var response = await backend._http.SendAsync(request, token);
				if (response.StatusCode != HttpStatusCode.Unauthorized)
				{
					return response;
				}
				response.Dispose();
				if (attempt == 0)
				{
					await RefreshAsync(token);
				}
			}
			throw new OperatorSignInRequiredException();
		}

		private sealed record Registration(Guid Id, bool Closed);
	}
} // end class
