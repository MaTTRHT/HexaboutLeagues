using System.Threading;
using System.Threading.Tasks;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// What the client knows about the Leagues feature flag (D16): a failed fetch falls back to
    /// the last cached value; with no cache the feature is unavailable.
    /// </summary>
    public enum LeagueFlagOutcome
    {
        Enabled,
        Disabled,
        Unavailable
    }

    /// <summary>Source of the Leagues feature flag. Never throws for network or server failures.</summary>
    public interface ILeagueConfigSource
    {
        Task<LeagueFlagOutcome> GetLeaguesEnabledAsync(CancellationToken cancellationToken);
    }
}
