using HawkNet.Core;
using Xunit;

namespace HawkNet.Tests
{
	public class EventDispatcherTests
	{
		/// <summary>Prepares the service registry for the dispatcher test.</summary>
		public EventDispatcherTests()
		{
			Services.ClearForTests();
		}

		/// <summary>Verifies that dispatch invokes the subscribed event handler.</summary>
		[Fact]
		public async Task DispatchAsyncInvokesSubscribedHandler()
		{
			var dispatcher = new EventDispatcher();
			TestEvent? receivedEvent = null;
			dispatcher.Subscribe<TestEvent>((gameEvent, _) =>
			{
				receivedEvent = gameEvent;
				return Task.CompletedTask;
			});

			await dispatcher.DispatchAsync(new TestEvent(42));

			Assert.Equal(42, receivedEvent?.Value);
		}

		/// <summary>Verifies that event handlers are invoked sequentially.</summary>
		[Fact]
		public async Task DispatchAsyncInvokesHandlersSequentially()
		{
			var dispatcher = new EventDispatcher();
			var order = new List<int>();
			dispatcher.Subscribe<TestEvent>((_, _) =>
			{
				order.Add(1);
				return Task.CompletedTask;
			});
			dispatcher.Subscribe<TestEvent>((_, _) =>
			{
				order.Add(2);
				return Task.CompletedTask;
			});

			await dispatcher.DispatchAsync(new TestEvent(1));

			Assert.Equal(new[] { 1, 2 }, order);
		}

		/// <summary>Verifies that disposing a subscription removes its handler.</summary>
		[Fact]
		public async Task SubscriptionDisposeUnsubscribesHandler()
		{
			var dispatcher = new EventDispatcher();
			int callCount = 0;
			var subscription = dispatcher.Subscribe<TestEvent>((_, _) =>
			{
				callCount++;
				return Task.CompletedTask;
			});

			subscription.Dispose();
			await dispatcher.DispatchAsync(new TestEvent(1));

			Assert.Equal(0, callCount);
		}

		/// <summary>Verifies that a failing event handler is isolated from the remaining handlers.</summary>
		[Fact]
		public async Task DispatchAsyncIsolatesHandlerErrors()
		{
			var dispatcher = new EventDispatcher();
			int successfulHandlerCount = 0;
			dispatcher.Subscribe<TestEvent>((_, _) => throw new InvalidOperationException("expected test failure"));
			dispatcher.Subscribe<TestEvent>((_, _) =>
			{
				successfulHandlerCount++;
				return Task.CompletedTask;
			});

			await dispatcher.DispatchAsync(new TestEvent(1));

			Assert.Equal(1, successfulHandlerCount);
		}

		/// <summary>Verifies that the dispatcher can be resolved through the service registry.</summary>
		[Fact]
		public async Task EventDispatcherCanBeRegisteredAndRetrievedAsService()
		{
			var dispatcher = new EventDispatcher();
			Services.RegisterService(dispatcher);

			var resolvedDispatcher = await Services.GetAsync<EventDispatcher>();

			Assert.Same(dispatcher, resolvedDispatcher);
			Assert.Equal(ServiceState.Ready, dispatcher.State);
			Assert.True(Services.IsReady<EventDispatcher>());
		}

		/// <summary>Verifies that shutting down the dispatcher clears its subscriptions.</summary>
		[Fact]
		public async Task EventDispatcherShutdownClearsSubscriptions()
		{
			var dispatcher = new EventDispatcher();
			int callCount = 0;
			dispatcher.Subscribe<TestEvent>((_, _) =>
			{
				callCount++;
				return Task.CompletedTask;
			});
			Services.RegisterService(dispatcher);
			await Services.GetAsync<EventDispatcher>();

			await Services.ShutdownAsync();
			await dispatcher.DispatchAsync(new TestEvent(1));

			Assert.Equal(0, callCount);
			Assert.Equal(ServiceState.NotInitialized, dispatcher.State);
		}

		/// <summary>Carries a test value through the event dispatcher.</summary>
		private readonly record struct TestEvent(int Value) : IGameEvent;
	}
}
