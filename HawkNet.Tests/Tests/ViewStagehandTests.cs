using HawkNet.Core.UI;
using Xunit;

namespace HawkNet.Tests.Tests;

public sealed class ViewStagehandTests
{
    private static readonly string[] Features =
    {
        """
        {
          "entryPoints": { "Startup": { "replacePage": "SignIn" } },
          "pages": {
            "SignIn": { "actions": {
              "Edit": { "openModal": "Config" },
              "Inspect": { "pushPage": "Details" },
              "Enter": { "replacePage": "Details" }
            }},
            "Details": { "actions": {
              "Inspect": { "pushPage": "Details" },
              "Back": { "popPage": true }
            }}
          }
        }
        """,
        """
        { "modals": { "Config": { "actions": { "Cancel": { "closeModal": {} } } } } }
        """
    };

    /// <summary>Input returns before modal cleanup completes.</summary>
    [Fact]
    public async Task ClosingModalReturnsFocusAtExitStart()
    {
        var host = new Host();
        var stage = new ViewStagehand(host, Features);
        await stage.StartAsync("Startup");
        var login = host.Views.Single();
        await stage.DispatchAsync("Edit");
        var config = host.Views.Last();
        host.Exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await stage.DispatchAsync("Cancel");
        Assert.Same(login, stage.TopView);
        Assert.Equal(new[] { "prepare", "focus", "unfocus", "focus" }, login.Events);
        Assert.Equal("closing", config.Events.Last());
        host.Exit.SetResult(true);
        await config.Released.Task;
        Assert.Equal(new[] { "prepare", "focus", "unfocus", "closing", "closed", "release" }, config.Events);
        await stage.ShutdownAsync();
    }

    /// <summary>A superseded load cannot steal focus even when cancellation is ignored.</summary>
    [Fact]
    public async Task LatestPreparationWins()
    {
        var host = new Host();
        var stage = new ViewStagehand(host, Features);
        await stage.StartAsync("Startup");
        host.Preparation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = stage.DispatchAsync("Edit");
        Assert.Same(first, stage.DispatchAsync("Edit"));
        var gate = host.Preparation;
        host.Preparation = null;
        await stage.DispatchAsync("Enter");
        gate.SetResult(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Same(host.Views[2], stage.TopView);
        Assert.Equal(new[] { "prepare", "release" }, host.Views[1].Events);
        Assert.Equal(1, stage.StackCount);
        await stage.ShutdownAsync();
    }

    /// <summary>Repeated IDs preserve separate state and clearing keeps the focused instance.</summary>
    [Fact]
    public async Task PushPopAndClearPreserveInstances()
    {
        var host = new Host();
        var stage = new ViewStagehand(host, Features);
        await stage.StartAsync("Startup");
        await stage.DispatchAsync("Inspect", 1);
        var original = host.Views.Last();
        await stage.DispatchAsync("Inspect", 2);
        Assert.Equal(2, host.Views.Last().Payload);
        await stage.DispatchAsync("Back");
        Assert.Same(original, stage.TopView);
        Assert.Equal(1, original.Payload);
        var before = original.Events.ToArray();
        int transitions = host.Transitions;
        await stage.ClearStackExceptTopAsync();
        await stage.ClearStackExceptTopAsync();
        Assert.Equal(transitions, host.Transitions);
        Assert.Same(original, Assert.Single(stage.GetStackSnapshot()).View);
        Assert.Equal(before, original.Events);
        await stage.ShutdownAsync();
        Assert.All(host.Views, view => Assert.Single(view.Events, item => item == "release"));
    }

    /// <summary>Missing cross-feature destinations are rejected during map construction.</summary>
    [Fact]
    public void MissingFeatureFailsValidation()
    {
        var error = Assert.Throws<FormatException>(() => new ViewStagehand(new Host(), Features.Take(1)));
        Assert.Contains("SignIn.Edit", error.Message);
    }

    /// <summary>Handlers run immediately even while outgoing focus is held by the display minimum.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(120)]
    public async Task MinimumGatesOnlyOutgoingNavigation(int? minimum)
    {
        var map = """
            { "entryPoints": { "Start": { "replacePage": "Loading" } },
              "pages": {
                "Loading": { MINIMUM "actions": { "Check": { "run": "Ready", "branchOnResult": { "Ok": { "replacePage": "Home" } } } } },
                "Home": { "actions": {} }
              } }
            """.Replace("MINIMUM", minimum.HasValue ? $"\"minimumDisplayMilliseconds\": {minimum}," : "");
        bool called = false;
        var stage = new ViewStagehand(new Host(), [map], new Dictionary<string, ViewActionHandler>
        {
            ["Ready"] = (_, _) =>
            {
                called = true;
                return Task.FromResult(new ViewActionResult("Ok"));
            }
        });
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await stage.StartAsync("Start");
        var next = stage.DispatchAsync("Check");
        Assert.True(called);
        if (minimum.GetValueOrDefault() == 0)
        {
            Assert.True(next.IsCompletedSuccessfully);
        }
        await next;
        Assert.True(timer.ElapsedMilliseconds >= minimum.GetValueOrDefault());
        await stage.ShutdownAsync();
    }

    /// <summary>Clearing covered pages, external cancellation and shutdown cancel delayed modal exits.</summary>
    [Theory]
    [InlineData("clear")]
    [InlineData("cancel")]
    [InlineData("shutdown")]
    public async Task DelayedPopCanBeInterrupted(string operation)
    {
        var maps = Features.Select(json => json.Replace("\"Config\": { \"actions\"", "\"Config\": { \"minimumDisplayMilliseconds\": 60000, \"actions\""));
        var stage = new ViewStagehand(new Host(), maps);
        await stage.StartAsync("Startup");
        await stage.DispatchAsync("Edit");
        using var cancellation = new CancellationTokenSource();
        var pop = stage.DispatchAsync("Cancel", cancellation.Token);
        Assert.False(pop.IsCompleted);
        if (operation == "clear")
        {
            await stage.ClearStackExceptTopAsync();
        }
        else if (operation == "cancel")
        {
            cancellation.Cancel();
        }
        else
        {
            await stage.ShutdownAsync();
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pop);
        await stage.ShutdownAsync();
    }

    /// <summary>Negative display durations are rejected during map validation.</summary>
    [Fact]
    public void RejectsNegativeMinimum()
    {
        var maps = Features.Select(json => json.Replace("\"Config\": { \"actions\"", "\"Config\": { \"minimumDisplayMilliseconds\": -1, \"actions\""));
        Assert.Throws<FormatException>(() => new ViewStagehand(new Host(), maps));
    }

    private sealed class Host : IViewHost
    {
        internal List<TestView> Views { get; } = new();
        internal TaskCompletionSource<bool>? Exit { get; set; }
        internal TaskCompletionSource<bool>? Preparation { get; set; }
        internal int Transitions { get; private set; }

        /// <inheritdoc/>
        public Task<IView> LoadViewAsync(string viewId, CancellationToken cancellationToken)
        {
            var view = new TestView { Gate = Preparation?.Task };
            Views.Add(view);
            return Task.FromResult<IView>(view);
        }

        /// <inheritdoc/>
        public Task BeginTransition(ViewEntry? previous, ViewEntry? current, bool removePrevious)
        {
            Transitions++;
            return Exit?.Task ?? Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task ReleaseViewAsync(IView view)
        {
            var instance = (TestView)view;
            instance.Events.Add("release");
            instance.Released.SetResult(true);
            return Task.CompletedTask;
        }
    }

    private sealed class TestView : IView
    {
        internal List<string> Events { get; } = new();
        internal TaskCompletionSource<bool> Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal Task? Gate { get; init; }
        internal object? Payload { get; private set; }

        /// <inheritdoc/>
        public Task BeforeOpenAsync(object? payload, CancellationToken cancellationToken)
        {
            Payload = payload;
            Events.Add("prepare");
            return Gate ?? Task.CompletedTask;
        }

        /// <inheritdoc/>
        public void OnFocus() => Events.Add("focus");

        /// <inheritdoc/>
        public void OnUnfocus() => Events.Add("unfocus");

        /// <inheritdoc/>
        public void OnClosing() => Events.Add("closing");

        /// <inheritdoc/>
        public void OnClosed() => Events.Add("closed");
    }
}
