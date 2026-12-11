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
		/// <summary>Initializes the requested service and its dependencies in this registry.</summary>
		Task<TService> GetAsync<TService>(CancellationToken token = default) where TService : class;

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

	public static class Services
	{
		//---- Variables
		//--------------
		private static readonly object _lock = new();
		private static readonly AsyncLocal<ServiceEntry?> _starting = new();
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

			return WaitForServiceAsync<T>(_starting.Value, entry, token);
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

			var parent = _starting.Value;
			_starting.Value = entry;
			try
			{
				service.RegisterServices();
				_ = StartServiceAsync(entry);
			}
			catch(Exception error)
			{
				entry.Completion.TrySetException(error);
				lock(_lock)
				{
					if(_services.TryGetValue(typeof(T), out var current) && current == entry)
					{
						_services.Remove(typeof(T));
					}
				}

				throw;
			}
			finally
			{
				_starting.Value = parent;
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
		private static async Task<T> WaitForServiceAsync<T>(ServiceEntry? caller, ServiceEntry target, CancellationToken token)
			where T : class, IService
		{
			if(caller == null || caller.StartupTask.IsCompleted || target.StartupTask.IsCompleted)
			{
				return await GetReadyServiceAsync<T>(target, token);
			}

			lock(_lock)
			{
				if(CanReach(target, caller, new HashSet<ServiceEntry>()))
				{
					throw new InvalidOperationException($"Circular startup wait between '{caller.Service.GetType().Name}' and '{typeof(T).Name}'.");
				}
				caller.Waits.Add(target);
			}
			try
			{
				return await GetReadyServiceAsync<T>(target, token);
			}
			finally
			{
				lock(_lock)
				{
					caller.Waits.Remove(target);
				}
			}
		}

		private static bool CanReach(ServiceEntry entry, ServiceEntry target, HashSet<ServiceEntry> visited)
		{
			if(entry.StartupTask.IsCompleted || !visited.Add(entry))
			{
				return false;
			}
			return entry == target || entry.Waits.Any(next => CanReach(next, target, visited));
		}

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

		private static async Task StartServiceAsync(ServiceEntry entry)
		{
			try
			{
				await entry.Service.CreateAsync();
				await entry.Service.InitializeAsync();
				entry.Completion.SetResult(true);
			}
			catch(OperationCanceledException error)
			{
				entry.Completion.TrySetCanceled(error.CancellationToken);
			}
			catch(Exception error)
			{
				entry.Completion.SetException(error);
			}
		}

		private sealed class ServiceEntry
		{
			public List<ServiceEntry> Waits { get; } = new();
			public IService Service { get; }
			public TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public Task StartupTask => Completion.Task;

			/// <summary>Records a service and its startup state.</summary>
			public ServiceEntry(IService service)
			{
				Service = service;
			}
		}
	}
}
