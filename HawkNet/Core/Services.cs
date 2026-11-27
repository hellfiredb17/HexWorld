/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

namespace HawkNet.Core
{
	public enum ServiceState
	{
		NotInitialized,
		Initializing,
		Ready,
		Error
	}

	public interface IService
	{
		ServiceState State { get; }

		/// <summary>Begins the service creation stage before initialization.</summary>
		Task CreateAsync(CancellationToken token = default);
		/// <summary>Initializes the service for use.</summary>
		Task InitializeAsync(CancellationToken token = default);
		/// <summary>Stops the service and releases its active resources.</summary>
		Task ShutdownAsync(CancellationToken token = default);

		/// <summary>Registers dependencies provided during service startup.</summary>
		void RegisterServices();
		/// <summary>Runs the service's cleanup hook when its registration is removed.</summary>
		void UnregisterServices();
	}

	public interface IServiceRegistry
	{
		/// <summary>Registers the instance for its service type, rejecting duplicate registrations.</summary>
		void Register<TService>(TService service)
			where TService : class;

		/// <summary>Sets the service instance for the requested type, replacing any previous registration.</summary>
		void Replace<TService>(TService service)
			where TService : class;

		/// <summary>Returns the registered service of the requested type or throws if it is missing.</summary>
		TService Get<TService>()
			where TService : class;

		/// <summary>Returns true and supplies the registered service if its type is available.</summary>
		bool TryGet<TService>(out TService service)
			where TService : class;
	}

	public sealed class ServiceRegistry : IServiceRegistry
	{
		private readonly Dictionary<Type, object> _services = new();

		/// <summary>Registers the instance for its service type, rejecting duplicate registrations.</summary>
		public void Register<TService>(TService service)
			where TService : class
		{
			HawkNet.Core.Guard.NotNull(service);

			if(!_services.TryAdd(typeof(TService), service))
			{
				throw new InvalidOperationException($"Service '{typeof(TService).Name}' is already registered.");
			}
		}

		/// <summary>Sets the service instance for the requested type, replacing any previous registration.</summary>
		public void Replace<TService>(TService service)
			where TService : class
		{
			HawkNet.Core.Guard.NotNull(service);
			_services[typeof(TService)] = service;
		}

		/// <summary>Returns the registered service of the requested type or throws if it is missing.</summary>
		public TService Get<TService>()
			where TService : class
		{
			if(!TryGet<TService>(out var service))
			{
				throw new InvalidOperationException($"Service '{typeof(TService).Name}' is not registered.");
			}

			return service;
		}

		/// <summary>Returns true and supplies the registered service if its type is available.</summary>
		public bool TryGet<TService>(out TService service)
			where TService : class
		{
			if(_services.TryGetValue(typeof(TService), out var value) && value is TService typedService)
			{
				service = typedService;
				return true;
			}

			service = null!;
			return false;
		}
	}

	public static class Services
	{
		//---- Variables
		//--------------
		private static readonly object _lock = new();
		private static readonly Dictionary<Type, ServiceEntry> _services = new();

		//---- Public
		//-----------
		/// <summary>Waits for the registered service to finish initialization and returns it.</summary>
		public static Task<T> GetAsync<T>(CancellationToken token = default)
			where T : class, IService
		{
			ServiceEntry entry;
			lock(_lock)
			{
				if(!_services.TryGetValue(typeof(T), out entry!))
				{
					throw new InvalidOperationException($"Service '{typeof(T).Name}' is not registered.");
				}
			}

			return GetReadyServiceAsync<T>(entry, token);
		}

		/// <summary>Returns whether the registered service completed startup and is ready.</summary>
		public static bool IsReady<T>()
			where T : class, IService
		{
			lock(_lock)
			{
				return _services.TryGetValue(typeof(T), out var entry)
					&& entry.Service.State == ServiceState.Ready
					&& entry.StartupTask.IsCompletedSuccessfully;
			}
		}

		/// <summary>Registers the service and starts its creation and initialization.</summary>
		public static void RegisterService<T>(T service)
			where T : class, IService
		{
			HawkNet.Core.Guard.NotNull(service);

			ServiceEntry entry;
			lock(_lock)
			{
				if(_services.ContainsKey(typeof(T)))
				{
					throw new InvalidOperationException($"Service '{typeof(T).Name}' is already registered.");
				}

				entry = new ServiceEntry(service);
				_services.Add(typeof(T), entry);
			}

			try
			{
				service.RegisterServices();
				entry.StartupTask = StartServiceAsync(service);
			}
			catch
			{
				lock(_lock)
				{
					_services.Remove(typeof(T));
				}

				throw;
			}
		}

		/// <summary>Removes the registered service and invokes its unregistration hook if present.</summary>
		public static bool UnregisterService<T>()
			where T : class, IService
		{
			ServiceEntry entry;
			lock(_lock)
			{
				if(!_services.Remove(typeof(T), out entry!))
				{
					return false;
				}
			}

			entry.Service.UnregisterServices();
			return true;
		}

		/// <summary>Clears the registry and shuts down its services after their startup tasks settle.</summary>
		public static async Task ShutdownAsync(CancellationToken token = default)
		{
			ServiceEntry[] entries;
			lock(_lock)
			{
				entries = _services.Values.ToArray();
				_services.Clear();
			}

			foreach(var entry in entries)
			{
				try
				{
					await entry.StartupTask;
				}
				catch
				{
					// Shutdown should still give the service a chance to clean up after a failed startup.
				}

				await entry.Service.ShutdownAsync(token);
				entry.Service.UnregisterServices();
			}
		}

		internal static void ClearForTests()
		{
			lock(_lock)
			{
				_services.Clear();
			}
		}

		//---- Private
		//------------
		private static async Task<T> GetReadyServiceAsync<T>(ServiceEntry entry, CancellationToken token)
			where T : class, IService
		{
			if(entry.Service.State == ServiceState.Error)
			{
				throw new InvalidOperationException($"Service '{typeof(T).Name}' is in an error state.");
			}

			await TaskCompatibility.WaitAsync(entry.StartupTask, token);

			if(entry.Service.State == ServiceState.Error)
			{
				throw new InvalidOperationException($"Service '{typeof(T).Name}' is in an error state.");
			}

			if(entry.Service.State != ServiceState.Ready)
			{
				throw new InvalidOperationException($"Service '{typeof(T).Name}' is not ready.");
			}

			return (T)entry.Service;
		}

		private static async Task StartServiceAsync(IService service)
		{
			await service.CreateAsync();
			await service.InitializeAsync();
		}

		private sealed class ServiceEntry
		{
			public IService Service { get; }
			public Task StartupTask { get; set; } = Task.CompletedTask;

			/// <summary>Records a service and its startup state.</summary>
			public ServiceEntry(IService service)
			{
				Service = service;
			}
		}
	}
}
