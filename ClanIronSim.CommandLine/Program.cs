using ClanIronSim.CommandLine;
using HawkNet.CommandLine;

if (args.FirstOrDefault() == "managed")
{
    return await ManagedHost.RunAsync(args);
}

return await CommandLineProgram.RunAsync(args, [new ClanIronCliExtension()], applicationName: "claniron");
