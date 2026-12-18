using System.Runtime.InteropServices;
using ClanIronSim.HawkNet.Hosting;
using HawkNet.Backend;
using HawkNet.Core.Server;

namespace ClanIronSim.CommandLine;

internal static class ManagedHost
{
    internal static async Task<int> RunAsync(string[] args)
    {
        if (args is not [_, _, _, _, "list"] and not [_, _, _, _, "create" or "recover", _])
        {
            Console.Error.WriteLine("Usage: claniron managed <operator.json> <game-server.json> <storage> (list | create <name> | recover <id>)");
            Console.Error.WriteLine("Set HAWKNET_OPERATOR_EMAIL and HAWKNET_OPERATOR_PASSWORD in the environment.");
            return 2;
        }

        using var stop = new CancellationTokenSource();
        void Interrupt(object? sender, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            stop.Cancel();
        }

        using var termination = OperatingSystem.IsWindows() ? null :
            PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                stop.Cancel();
            });
        Console.CancelKeyPress += Interrupt;
        try
        {
            using var settings = new Operator();
            if (!File.Exists(args[1]))
            {
                throw new FileNotFoundException("Supply an existing operator configuration file.");
            }
            var result = await settings.ConfigureFromFileAsync(args[1], stop.Token);
            if (!result.Success || !settings.IsReady)
            {
                throw new InvalidOperationException("Supply a configured operator backend.");
            }
            Task<IOperatorSession> SignInAsync(CancellationToken token) => settings.CreateBackend().SignInAsync(
                RequireSetting("HAWKNET_OPERATOR_EMAIL"), RequireSetting("HAWKNET_OPERATOR_PASSWORD"), token);
            var sessions = new HostedSessionRecovery((IHostedGameSession)await SignInAsync(stop.Token), SignInAsync);
            var games = new GameManagement(() => sessions.Current, args[2], args[3], useProfileNetwork: true);
            await RunGameAsync(games, sessions, args, stop.Token);
            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= Interrupt;
        }
    }

    private static async Task RunGameAsync(IGameManagement games, HostedSessionRecovery sessions, string[] args, CancellationToken token)
    {
        try
        {
            if (args[4] == "list")
            {
                foreach (var row in await games.ListInterruptedAsync(token))
                {
                    Console.WriteLine($"{row.Id} {row.ServerName} {row.SavedAt:O} {row.Warning}");
                }
                return;
            }

            Guid id;
            if (args[4] == "create")
            {
                id = await games.CreateAsync(args[5], token: token);
            }
            else
            {
                id = Guid.Parse(args[5]);
                await games.RecoverAsync(id, token);
            }
            Console.WriteLine($"Hosting game {id}");
            int retryDelay = 0;
            while (games.HasRunningGames)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                if (retryDelay > 0)
                {
                    retryDelay--;
                    continue;
                }
                try
                {
                    await sessions.RenewIfRequiredAsync(token);
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    Console.Error.WriteLine("Operator sign-in failed. Retrying in 30 seconds.");
                    retryDelay = 29;
                }
            }
        }
        finally
        {
            await games.ShutdownAsync();
        }
    }

    private static string RequireSetting(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"Set {name}.") : value;
    }
}
