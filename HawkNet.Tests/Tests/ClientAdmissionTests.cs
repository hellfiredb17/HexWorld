using HawkNet.Core.Client;
using HawkNet.CoreUx.Client.Services;
using HawkNet.CoreUx.Client.ViewModels;
using Xunit;

namespace HawkNet.Tests;

public sealed class ClientAdmissionTests
{
    /// <summary>Only an explicit ready response admits a queued player to the playable match.</summary>
    [Theory]
    [InlineData("ready")]
    [InlineData("leave")]
    [InlineData("disconnect")]
    [InlineData("failure")]
    public async Task MatchWaitsForCharacter(string outcome)
    {
        var states = new MockClientStateManager();
        var launcher = new MockClientLauncher();
        var runtime = new AdmissionRuntime();
        var client = new ClientMainViewModel(new GameClientConfig(), launcher, states,
            () => new MockClientChatLobbyRuntime(), () => runtime);
        states.ChangeState("match");
        var queue = Assert.IsType<SpawnQueueViewModel>(client.CurrentViewModel);
        Assert.Contains("position in line is 2", queue.Status);
        states.ChangeState("match");
        Assert.Same(queue, client.CurrentViewModel);
        switch (outcome)
        {
            case "leave":
                queue.CancelCommand.Execute(null);
                break;
            case "disconnect":
                states.Disconnect();
                break;
            case "failure":
                runtime.Result.SetException(new InvalidOperationException("Spawn failed"));
                break;
            default:
                runtime.Result.SetResult(0);
                break;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (client.CurrentViewModel == queue || (outcome == "failure" && !client.HasErrorPopup))
        {
            await Task.Delay(10, timeout.Token);
        }
        if (outcome == "ready")
        {
            Assert.IsType<ClientMatchViewModel>(client.CurrentViewModel).Dispose();
            Assert.Equal(0, launcher.DisconnectRequestCount);
        }
        else
        {
            Assert.Same(client.ConnectionSetup, client.CurrentViewModel);
            Assert.Equal(1, launcher.DisconnectRequestCount);
            Assert.Equal(outcome != "leave", client.HasErrorPopup);
        }
    }

    private sealed class AdmissionRuntime : MockClientMatchRuntime, IClientAdmissionRuntime
    {
        private int _requests;
        internal TaskCompletionSource<int> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc/>
        public Task<int> GetQueuePositionAsync(CancellationToken token) =>
            ++_requests == 1 ? Task.FromResult(2) : Result.Task.WaitAsync(token);
    }
}
