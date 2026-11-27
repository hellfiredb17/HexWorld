using HawkNet.Core.Server;

namespace ClanIronSim.HawkNet;

public sealed class ClanIronSimMatchModule : IHawkNetServerModule
{
    private readonly ClanIronSimMatchSettings _settings;

    /// <summary>Creates a module that registers the configured simulation match.</summary>
    public ClanIronSimMatchModule()
        : this(new ClanIronSimMatchSettings())
    {
    }

    /// <summary>Creates a module that registers the configured simulation match.</summary>
    public ClanIronSimMatchModule(ClanIronSimMatchSettings settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>Registers the ClanIron match variant using the server's module options.</summary>
    public void Configure(IHawkNetServerBuilder builder)
    {
        if (builder is null)
        {
            throw new ArgumentNullException(nameof(builder));
        }
		ClanIronSimMatchSettings settings = builder.GetOptions("clan_iron", _settings);

        builder.RegisterMatchVariant(
            string.IsNullOrWhiteSpace(settings.VariantId) ? "clan_iron" : settings.VariantId,
            _ => new ClanIronSimMatch(settings));
    }
}
