using HawkNet.Core;
using Xunit;

namespace HawkNet.Tests
{
	[Collection(ServicesCollection.Name)]
	public class ServicesTests : IDisposable
	{
		/// <summary>Clears the service registry before each test.</summary>
		public ServicesTests()
		{
			Services.ClearForTests();
		}

		/// <summary>Clears the service registry after each test.</summary>
		public void Dispose()
		{
			Services.ClearForTests();
		}

		/// <summary>Verifies that a ready service can be retrieved from the registry.</summary>
		[Fact]
		public async Task GetAsyncReturnsRegisteredReadyService()
		{
			var service = new TestService();
			Services.RegisterService(service);

			var result = await Services.GetAsync<TestService>();

			Assert.Same(service, result);
			Assert.Equal(ServiceState.Ready, service.State);
			Assert.Equal(1, service.CreateCount);
			Assert.Equal(1, service.InitializeCount);
			Assert.True(service.RegisterServicesCalled);
		}

		/// <summary>Verifies that duplicate service registration throws.</summary>
		[Fact]
		public void RegisterServiceDuplicateRegistrationThrows()
		{
			Services.RegisterService(new TestService());

			Assert.Throws<InvalidOperationException>(() => Services.RegisterService(new TestService()));
		}

		/// <summary>Verifies that service retrieval waits until initialization completes.</summary>
		[Fact]
		public async Task GetAsyncWaitsForInitializationToComplete()
		{
			var service = new BlockingService();
			Services.RegisterService(service);

			Task<BlockingService> getTask = Services.GetAsync<BlockingService>();
			await service.InitializeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

			Assert.False(getTask.IsCompleted);
			Assert.False(Services.IsReady<BlockingService>());

			service.AllowInitialize.SetResult();
			var result = await getTask.WaitAsync(TimeSpan.FromSeconds(2));

			Assert.Same(service, result);
			Assert.True(Services.IsReady<BlockingService>());
		}

		/// <summary>Verifies that concurrent callers await the same initialization.</summary>
		[Fact]
		public async Task GetAsyncMultipleCallersAwaitSameInitialization()
		{
			var service = new BlockingService();
			Services.RegisterService(service);

			Task<BlockingService> firstGetTask = Services.GetAsync<BlockingService>();
			Task<BlockingService> secondGetTask = Services.GetAsync<BlockingService>();
			await service.InitializeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

			service.AllowInitialize.SetResult();
			var firstResult = await firstGetTask.WaitAsync(TimeSpan.FromSeconds(2));
			var secondResult = await secondGetTask.WaitAsync(TimeSpan.FromSeconds(2));

			Assert.Same(service, firstResult);
			Assert.Same(service, secondResult);
			Assert.Equal(1, service.CreateCount);
			Assert.Equal(1, service.InitializeCount);
		}

		/// <summary>Verifies that readiness becomes true only after initialization finishes.</summary>
		[Fact]
		public async Task IsReadyIsFalseBeforeReadyAndTrueAfterReady()
		{
			var service = new BlockingService();
			Services.RegisterService(service);
			await service.InitializeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

			Assert.False(Services.IsReady<BlockingService>());

			service.AllowInitialize.SetResult();
			await Services.GetAsync<BlockingService>();

			Assert.True(Services.IsReady<BlockingService>());
		}

		/// <summary>Verifies that requesting an unregistered service throws.</summary>
		[Fact]
		public async Task GetAsyncUnregisteredServiceThrows()
		{
			await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetAsync<TestService>());
		}

		/// <summary>Verifies that requesting a service in the error state throws.</summary>
		[Fact]
		public async Task GetAsyncErrorStateThrows()
		{
			var service = new ErrorStateService();
			Services.RegisterService(service);

			await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetAsync<ErrorStateService>());
			Assert.False(Services.IsReady<ErrorStateService>());
		}

		/// <summary>Verifies that unregistration removes the service and invokes its cleanup hook.</summary>
		[Fact]
		public async Task UnregisterServiceRemovesServiceAndCallsUnregisterHook()
		{
			var service = new TestService();
			Services.RegisterService(service);

			bool removed = Services.UnregisterService<TestService>();

			Assert.True(removed);
			Assert.True(service.UnregisterServicesCalled);
			await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetAsync<TestService>());
		}

		/// <summary>Verifies that shutdown stops all registered services and clears the registry.</summary>
		[Fact]
		public async Task ShutdownAsyncShutsDownAndClearsRegisteredServices()
		{
			var service = new TestService();
			Services.RegisterService(service);

			await Services.ShutdownAsync();

			Assert.True(service.ShutdownCalled);
			Assert.True(service.UnregisterServicesCalled);
			await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetAsync<TestService>());
		}

		/// <summary>Verifies that clearing the test registry isolates static service state.</summary>
		[Fact]
		public async Task ClearForTestsPreventsStaticStateLeakage()
		{
			Services.RegisterService(new TestService());

			Services.ClearForTests();

			await Assert.ThrowsAsync<InvalidOperationException>(() => Services.GetAsync<TestService>());
		}

		/// <summary>Checks cycle rejection and rollback for forward registrations and aliased replacements.</summary>
		[Fact]
		public void RegistryValidatesProposedGraphBeforeCommitting()
		{
			var registry = new ServiceRegistry([
				new() { Name = nameof(TestService), Dependencies = [nameof(BlockingService)] },
				new() { Name = nameof(BlockingService), Dependencies = [nameof(ErrorStateService)] }
			]);
			var first = new TestService();
			var second = new BlockingService();
			registry.Register(first);
			registry.Register(second);
			Assert.Throws<InvalidOperationException>(() => registry.Replace<TestService>(second));
			Assert.Same(first, registry.Get<TestService>());

			var cycle = new ServiceRegistry([
				new() { Name = nameof(TestService), Dependencies = [nameof(BlockingService)] },
				new() { Name = nameof(BlockingService), Dependencies = [nameof(TestService)] }
			]);
			cycle.Register(first);
			var error = Assert.Throws<InvalidOperationException>(() => cycle.Register(second));
			Assert.Contains("TestService -> BlockingService -> TestService", error.Message);
			Assert.False(cycle.TryGet<BlockingService>(out _));
		}

		/// <summary>Checks forward dependencies, concurrent retrieval, aliases, and isolation between registries.</summary>
		[Fact]
		public async Task InstanceStartupWaitsForConfiguredDependencies()
		{
			var registry = new ServiceRegistry([
				new() { Name = nameof(TestService), Dependencies = [nameof(BlockingService)] }
			]);
			var dependent = new TestService();
			registry.Register(dependent);
			await Assert.ThrowsAsync<InvalidOperationException>(() => registry.GetAsync<TestService>());
			var dependency = new BlockingService();
			registry.Register(dependency);
			registry.Register<IService>(dependency);
			var startup = registry.InitializeAsync();
			await dependency.InitializeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
			var lookup = registry.GetAsync<TestService>();
			Assert.False(lookup.IsCompleted);
			Assert.Equal(0, dependent.InitializeCount);

			var other = new ServiceRegistry();
			other.Register(new TestService());
			Assert.NotSame(dependent, await other.GetAsync<TestService>());
			dependency.AllowInitialize.SetResult();
			await Task.WhenAll(startup, lookup).WaitAsync(TimeSpan.FromSeconds(2));
			Assert.Equal(1, dependent.InitializeCount);
			Assert.Equal(1, dependency.InitializeCount);
		}

		/// <summary>Exercises lookup while registration is still publishing a service's startup.</summary>
		[Fact]
		public async Task LookupDuringRegistrationWaitsForActualStartup()
		{
			using var release = new ManualResetEventSlim();
			var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var service = new RegistrationHookService(() =>
			{
				entered.SetResult();
				Assert.True(release.Wait(TimeSpan.FromSeconds(5)));
			});
			var registration = Task.Run(() => Services.RegisterService(service));
			try
			{
				await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
				var lookup = Services.GetAsync<RegistrationHookService>();
				Assert.False(lookup.IsCompleted);
				release.Set();
				Assert.Same(service, await lookup.WaitAsync(TimeSpan.FromSeconds(2)));
			}
			finally
			{
				release.Set();
				await registration;
			}
		}

		/// <summary>Checks that a startup callback cannot deadlock either registry by waiting for itself.</summary>
		[Fact]
		public async Task SelfWaitFailsDuringInitialization()
		{
			var registry = new ServiceRegistry();
			registry.Register(new SelfWaitingService(() => registry.GetAsync<SelfWaitingService>()));
			await Assert.ThrowsAsync<InvalidOperationException>(
				() => registry.InitializeAsync().WaitAsync(TimeSpan.FromSeconds(2)));

			Services.RegisterService(new SelfWaitingService(() => Services.GetAsync<SelfWaitingService>()));
			await Assert.ThrowsAsync<InvalidOperationException>(
				() => Services.GetAsync<SelfWaitingService>().WaitAsync(TimeSpan.FromSeconds(2)));
		}

		private sealed class SelfWaitingService(Func<Task> wait) : TestService
		{
			/// <summary>Attempts to resolve its own startup task.</summary>
			public override Task InitializeAsync(CancellationToken token = default) => wait();
		}

		private sealed class RegistrationHookService(Action hook) : TestService
		{
			/// <summary>Invokes the supplied callback during registration.</summary>
			public override void RegisterServices()
			{
				hook();
			}
		}

		private class TestService : IService
		{
			public ServiceState State { get; protected set; } = ServiceState.NotInitialized;
			public int CreateCount { get; protected set; }
			public int InitializeCount { get; protected set; }
			public bool RegisterServicesCalled { get; private set; }
			public bool UnregisterServicesCalled { get; private set; }
			public bool ShutdownCalled { get; private set; }

			/// <summary>Marks the service as initializing.</summary>
			public virtual Task CreateAsync(CancellationToken token = default)
			{
				CreateCount++;
				State = ServiceState.Initializing;
				return Task.CompletedTask;
			}

			/// <summary>Initializes the service for use.</summary>
			public virtual Task InitializeAsync(CancellationToken token = default)
			{
				InitializeCount++;
				State = ServiceState.Ready;
				return Task.CompletedTask;
			}

			/// <summary>Stops the service and releases its active resources.</summary>
			public virtual Task ShutdownAsync(CancellationToken token = default)
			{
				ShutdownCalled = true;
				State = ServiceState.NotInitialized;
				return Task.CompletedTask;
			}

			/// <summary>Records the lifecycle callback for the service test.</summary>
			public virtual void RegisterServices()
			{
				RegisterServicesCalled = true;
			}

			/// <summary>Records the lifecycle callback for the service test.</summary>
			public void UnregisterServices()
			{
				UnregisterServicesCalled = true;
			}
		}

		private sealed class BlockingService : TestService
		{
			public TaskCompletionSource InitializeStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource AllowInitialize { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			/// <summary>Signals the start of initialization and waits for the test to release it.</summary>
			public override async Task InitializeAsync(CancellationToken token = default)
			{
				InitializeCount++;
				InitializeStarted.TrySetResult();
				await AllowInitialize.Task.WaitAsync(token);
				State = ServiceState.Ready;
			}
		}

		private sealed class ErrorStateService : TestService
		{
			/// <summary>Places the test service in the error state.</summary>
			public override Task InitializeAsync(CancellationToken token = default)
			{
				InitializeCount++;
				State = ServiceState.Error;
				return Task.CompletedTask;
			}
		}
	}
}
