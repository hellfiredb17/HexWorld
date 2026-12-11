using System.Runtime.CompilerServices;

namespace HawkNet.Core
{
	public sealed class ServiceDefinition
	{
		public string Name { get; init; } = "";
		public string[] Dependencies { get; init; } = Array.Empty<string>();
	}

	public sealed class ServiceRegistry : IServiceRegistry
	{
		private readonly object _lock = new();
		private readonly SemaphoreSlim _lifecycle = new(1);
		private readonly AsyncLocal<object?> _callback = new();
		private volatile object? _activeCallback;
		private readonly Dictionary<Type, object> _services = new();
		private readonly Dictionary<string, string[]> _dependencies = new(StringComparer.Ordinal);
		private readonly List<IService> _started = new();
		private readonly HashSet<object> _reserved = new(InstanceComparer.Instance);

		private bool InCallback => _callback.Value is object scope && ReferenceEquals(scope, _activeCallback);

		/// <summary>Creates an empty registry with no configured dependencies.</summary>
		public ServiceRegistry() : this(Array.Empty<ServiceDefinition>())
		{
		}

		/// <summary>Uses registration type names to bind JSON dependency declarations to this registry.</summary>
		public ServiceRegistry(IEnumerable<ServiceDefinition> definitions)
		{
			Guard.NotNull(definitions);
			foreach(var definition in definitions)
			{
				if(string.IsNullOrWhiteSpace(definition?.Name) || definition!.Dependencies == null
					|| definition.Dependencies.Any(string.IsNullOrWhiteSpace)
					|| !_dependencies.TryAdd(definition.Name, definition.Dependencies.ToArray()))
				{
					throw new ArgumentException("Service definitions require unique names and valid dependency names.", nameof(definitions));
				}
			}
		}

		/// <summary>Registers a service after checking its dependency graph for cycles.</summary>
		public void Register<TService>(TService service) where TService : class
		{
			SetService(typeof(TService), service, false);
		}

		/// <summary>Replaces a registration if the resulting dependency graph is valid.</summary>
		public void Replace<TService>(TService service) where TService : class
		{
			SetService(typeof(TService), service, true);
		}

		/// <summary>Returns the registered instance for synchronous configuration.</summary>
		public TService Get<TService>() where TService : class
		{
			if(TryGet<TService>(out var service))
			{
				return service;
			}
			throw new InvalidOperationException($"Service '{typeof(TService).Name}' is not registered.");
		}

		/// <summary>Supplies the registered instance if it exists.</summary>
		public bool TryGet<TService>(out TService service) where TService : class
		{
			lock(_lock)
			{
				if(_services.TryGetValue(typeof(TService), out var value))
				{
					service = (TService)value;
					return true;
				}
				service = null!;
				return false;
			}
		}

		/// <summary>Returns a service when it and its dependencies have initialized.</summary>
		public async Task<TService> GetAsync<TService>(CancellationToken token = default) where TService : class
		{
			if(InCallback)
			{
				lock(_lock)
				{
					var dependency = Get<TService>();
					if(dependency is IService lifecycle && !_started.Any(s => ReferenceEquals(s, lifecycle)))
					{
						throw new InvalidOperationException($"A service callback requested uninitialized '{typeof(TService).Name}'. Declare the dependency in Services.");
					}
					return dependency;
				}
			}

			await _lifecycle.WaitAsync(token);
			try
			{
				return (TService)(await StartAsync(typeof(TService), token))!;
			}
			finally
			{
				_lifecycle.Release();
			}
		}

		/// <summary>Initializes registered services once per instance in dependency order.</summary>
		public async Task InitializeAsync(CancellationToken token = default)
		{
			EnsureOutsideCallback();
			await _lifecycle.WaitAsync(token);
			try
			{
				await StartAsync(null, token);
			}
			finally
			{
				_lifecycle.Release();
			}
		}

		/// <summary>Stops initialized services in reverse startup order and retains their registrations.</summary>
		public async Task ShutdownAsync(CancellationToken token = default)
		{
			EnsureOutsideCallback();
			await _lifecycle.WaitAsync(token);
			try
			{
				while(_started.Count > 0)
				{
					var service = _started[_started.Count - 1];
					_callback.Value = _activeCallback = new object();
					await service.ShutdownAsync(token);
					service.UnregisterServices();
					lock(_lock)
					{
						_started.RemoveAt(_started.Count - 1);
					}
				}
			}
			finally
			{
				_activeCallback = null;
				_callback.Value = null;
				_lifecycle.Release();
			}
		}

		private void EnsureOutsideCallback()
		{
			if(InCallback)
			{
				throw new InvalidOperationException("A service callback cannot restart or stop its registry.");
			}
		}

		private void SetService(Type type, object service, bool replace)
		{
			Guard.NotNull(service);
			lock(_lock)
			{
				bool exists = _services.TryGetValue(type, out var previous);
				if(exists && !replace)
				{
					throw new InvalidOperationException($"Service '{type.Name}' is already registered.");
				}
				if(ReferenceEquals(previous, service))
				{
					return;
				}
				if(_reserved.Contains(service) || (previous != null && _reserved.Contains(previous)))
				{
					throw new InvalidOperationException("This service is participating in startup.");
				}

				_services[type] = service;
				try
				{
					GetStartupOrder(null, false);
				}
				catch
				{
					if(exists)
					{
						_services[type] = previous!;
					}
					else
					{
						_services.Remove(type);
					}
					throw;
				}
			}
		}

		private async Task<object?> StartAsync(Type? rootType, CancellationToken token)
		{
			object? root = null;
			List<object> order;
			lock(_lock)
			{
				if(rootType != null && !_services.TryGetValue(rootType, out root))
				{
					throw new InvalidOperationException($"Service '{rootType.Name}' is not registered.");
				}
				order = GetStartupOrder(root, true);
				_reserved.UnionWith(order);
			}
			try
			{
				foreach(var service in order.OfType<IService>())
				{
					if(_started.Any(s => ReferenceEquals(s, service)))
					{
						continue;
					}
					token.ThrowIfCancellationRequested();
					_callback.Value = _activeCallback = new object();
					try
					{
						service.RegisterServices();
						await service.CreateAsync(token);
						await service.InitializeAsync(token);
						if(service.State != ServiceState.Ready)
						{
							throw new InvalidOperationException($"Service '{service.GetType().Name}' did not reach Ready.");
						}
					}
					catch
					{
						try
						{
							await service.ShutdownAsync();
						}
						finally
						{
							service.UnregisterServices();
						}
						throw;
					}
					lock(_lock)
					{
						_started.Add(service);
					}
				}
			}
			finally
			{
				_activeCallback = null;
				_callback.Value = null;
				lock(_lock)
				{
					_reserved.Clear();
				}
			}
			return root;
		}

		private List<object> GetStartupOrder(object? root, bool requireDependencies)
		{
			var names = new Dictionary<string, object>(StringComparer.Ordinal);
			var edges = new Dictionary<object, List<string>>(InstanceComparer.Instance);
			foreach(var binding in _services)
			{
				string name = binding.Key.Name;
				if(!names.TryAdd(name, binding.Value))
				{
					throw new InvalidOperationException($"Ambiguous service name '{name}'.");
				}
				if(!edges.TryGetValue(binding.Value, out var dependencies))
				{
					dependencies = new List<string>();
					edges.Add(binding.Value, dependencies);
				}
				if(_dependencies.TryGetValue(name, out var configured))
				{
					dependencies.AddRange(configured);
				}
			}

			var order = new List<object>();
			var visited = new HashSet<object>(InstanceComparer.Instance);
			var visiting = new HashSet<object>(InstanceComparer.Instance);
			var path = new List<string>();
			void Visit(object service, string name)
			{
				if(visited.Contains(service))
				{
					return;
				}
				if(!visiting.Add(service))
				{
					throw new InvalidOperationException($"Circular service dependency: {string.Join(" -> ", path)} -> {name}.");
				}
				path.Add(name);
				foreach(string dependency in edges[service])
				{
					if(names.TryGetValue(dependency, out var target))
					{
						Visit(target, dependency);
					}
					else if(requireDependencies)
					{
						throw new InvalidOperationException($"Service '{name}' requires missing service '{dependency}'.");
					}
				}
				path.RemoveAt(path.Count - 1);
				visiting.Remove(service);
				visited.Add(service);
				order.Add(service);
			}

			foreach(var binding in names)
			{
				if(root == null || ReferenceEquals(root, binding.Value))
				{
					Visit(binding.Value, binding.Key);
				}
			}
			return order;
		}

		private sealed class InstanceComparer : IEqualityComparer<object>
		{
			public static readonly InstanceComparer Instance = new();

			/// <summary>Compares registrations by instance identity.</summary>
			public new bool Equals(object? left, object? right) => ReferenceEquals(left, right);

			/// <summary>Returns the identity hash code for this instance.</summary>
			public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
		}
	}
}
