/*
 * Owner: Duncan Budinger
 * Project: HawkNet
 */

namespace HawkNet.Core
{
	public interface IGameEvent
	{
	}

	public interface IEventDispatcher
	{
		/// <summary>Registers a handler for the event type and returns a subscription that can be disposed to remove it.</summary>
		IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, Task> handler)
			where TEvent : IGameEvent;

		/// <summary>Invokes the handlers subscribed to this event type.</summary>
		Task DispatchAsync<TEvent>(TEvent gameEvent, CancellationToken token = default)
			where TEvent : IGameEvent;
	}

	/// <summary>
	/// Dispatches strongly typed in-process server events to async handlers.
	/// </summary>
	public class EventDispatcher : IEventDispatcher, IService
	{
		//---- Variables
		//--------------
		private readonly object _lock = new();
		private readonly Dictionary<Type, List<Subscription>> _subscriptions = new();
		private readonly ILogger _logger;
		private ServiceState _state = ServiceState.NotInitialized;

		//---- Properties
		//---------------
		public ServiceState State => _state;

		//---- Ctor
		//---------
		/// <summary>Creates a dispatcher with optional logging for handler failures.</summary>
		public EventDispatcher(ILogger? logger = null)
		{
			_logger = logger ?? NullLogger.Instance;
		}

		//---- Public
		//-----------
		/// <summary>Registers a handler for the event type and returns a subscription that can be disposed to remove it.</summary>
		public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, Task> handler)
			where TEvent : IGameEvent
		{
			HawkNet.Core.Guard.NotNull(handler);

			var eventType = typeof(TEvent);
			var subscription = new Subscription(this, eventType, async (gameEvent, token) =>
			{
				await handler((TEvent)gameEvent, token);
			});

			lock(_lock)
			{
				if(!_subscriptions.TryGetValue(eventType, out var subscriptions))
				{
					subscriptions = new List<Subscription>();
					_subscriptions[eventType] = subscriptions;
				}

				subscriptions.Add(subscription);
			}

			return subscription;
		}

		/// <summary>Invokes the handlers subscribed to this event type.</summary>
		public async Task DispatchAsync<TEvent>(TEvent gameEvent, CancellationToken token = default)
			where TEvent : IGameEvent
		{
			Subscription[] subscriptions;
			lock(_lock)
			{
				if(!_subscriptions.TryGetValue(typeof(TEvent), out var registeredSubscriptions))
				{
					return;
				}

				subscriptions = registeredSubscriptions.ToArray();
			}

			foreach(var subscription in subscriptions)
			{
				if(token.IsCancellationRequested)
				{
					return;
				}

				try
				{
					await subscription.InvokeAsync(gameEvent, token);
				}
				catch(OperationCanceledException) when (token.IsCancellationRequested)
				{
					return;
				}
				catch(Exception ex)
				{
					_logger.Exception(ex, $"Handler failed for {typeof(TEvent).Name}.", nameof(EventDispatcher));
				}
			}
		}

		/// <summary>Marks the service as initializing.</summary>
		public Task CreateAsync(CancellationToken token = default)
		{
			_state = ServiceState.Initializing;
			return Task.CompletedTask;
		}

		/// <summary>Marks the service as ready for use.</summary>
		public Task InitializeAsync(CancellationToken token = default)
		{
			_state = ServiceState.Ready;
			return Task.CompletedTask;
		}

		/// <summary>Clears subscriptions and resets the dispatcher lifecycle state.</summary>
		public Task ShutdownAsync(CancellationToken token = default)
		{
			UnsubscribeAll();
			_state = ServiceState.NotInitialized;
			return Task.CompletedTask;
		}

		/// <summary>Completes registration without adding dependent services.</summary>
		public void RegisterServices()
		{
		}

		/// <summary>Removes all registered event subscriptions.</summary>
		public void UnregisterServices()
		{
			UnsubscribeAll();
		}

		private void Unsubscribe(Subscription subscription)
		{
			lock(_lock)
			{
				if(_subscriptions.TryGetValue(subscription.EventType, out var subscriptions))
				{
					subscriptions.Remove(subscription);
					if(subscriptions.Count == 0)
					{
						_subscriptions.Remove(subscription.EventType);
					}
				}
			}
		}

		private void UnsubscribeAll()
		{
			lock(_lock)
			{
				foreach(var subscriptions in _subscriptions.Values)
				{
					foreach(var subscription in subscriptions)
					{
						subscription.MarkDisposed();
					}
				}

				_subscriptions.Clear();
			}
		}

		private sealed class Subscription : IDisposable
		{
			private readonly EventDispatcher _dispatcher;
			private readonly Func<IGameEvent, CancellationToken, Task> _handler;
			private int _disposed;

			public Type EventType { get; }

			/// <summary>Associates the handler with its dispatcher and event type.</summary>
			public Subscription(EventDispatcher dispatcher, Type eventType, Func<IGameEvent, CancellationToken, Task> handler)
			{
				_dispatcher = dispatcher;
				EventType = eventType;
				_handler = handler;
			}

			/// <summary>Invokes the event handler if the subscription is still active.</summary>
			public Task InvokeAsync(IGameEvent gameEvent, CancellationToken token)
			{
				if(Volatile.Read(ref _disposed) == 1)
				{
					return Task.CompletedTask;
				}

				return _handler(gameEvent, token);
			}

			/// <summary>Unsubscribes the event handler from its dispatcher.</summary>
			public void Dispose()
			{
				if(Interlocked.Exchange(ref _disposed, 1) == 1)
				{
					return;
				}

				_dispatcher.Unsubscribe(this);
			}

			/// <summary>Marks the subscription inactive so subsequent invocations skip its handler.</summary>
			public void MarkDisposed()
			{
				Interlocked.Exchange(ref _disposed, 1);
			}
		}
	}
}
