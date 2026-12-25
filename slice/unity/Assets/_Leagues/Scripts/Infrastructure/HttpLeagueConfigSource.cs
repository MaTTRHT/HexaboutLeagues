using System;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using UnityEngine;

namespace Hexabout.Leagues.Infrastructure
{
    /// <summary>Reads the Leagues flag out of the remote config <c>data</c> node. Absent or non-boolean is an error, never "off".</summary>
    public static class ConfigResponseMapper
    {
        public static bool TryGetLeaguesEnabled(JsonValue data, out bool leaguesEnabled, out string error)
        {
            leaguesEnabled = false;
            error = null;

            if (data == null || data.Kind != JsonKind.Object)
            {
                error = "Config data is not an object.";
                return false;
            }

            JsonValue flag = data.Member("leaguesEnabled");
            if (flag == null || flag.Kind != JsonKind.Bool)
            {
                error = "leaguesEnabled is missing or not a boolean.";
                return false;
            }

            leaguesEnabled = flag.Bool;
            return true;
        }
    }

    /// <summary>Last flag value the server confirmed. Survives restarts so a failed fetch has something to fall back to (D16).</summary>
    public interface ILeagueFlagCache
    {
        bool TryGetEnabled(out bool enabled);

        void Store(bool enabled);
    }

    public sealed class PlayerPrefsLeagueFlagCache : ILeagueFlagCache
    {
        private const string KeyPrefix = "hexabout.leagues.leaguesEnabled.v1:";

        private readonly string key;

        // The flag is per app version (D15), so a value cached by another version is not reused.
        public PlayerPrefsLeagueFlagCache(string appVersion)
        {
            key = KeyPrefix + appVersion;
        }

        public bool TryGetEnabled(out bool enabled)
        {
            enabled = false;
            if (!PlayerPrefs.HasKey(key))
            {
                return false;
            }

            enabled = PlayerPrefs.GetInt(key) == 1;
            return true;
        }

        public void Store(bool enabled)
        {
            PlayerPrefs.SetInt(key, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// <summary>
    /// Leagues flag per D16: fetch failure returns the last cached value, and Unavailable when
    /// there is none. Never throws for network or server failures.
    /// </summary>
    public sealed class HttpLeagueConfigSource : ILeagueConfigSource
    {
        public const string ConfigPath = "/v1/config";

        private readonly ILeagueApi api;
        private readonly LeagueSession session;
        private readonly ILeagueFlagCache cache;

        public HttpLeagueConfigSource(ILeagueApi api, LeagueSession session, ILeagueFlagCache cache)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
            this.cache = cache ?? throw new ArgumentNullException(nameof(cache));
        }

        public async Task<LeagueFlagOutcome> GetLeaguesEnabledAsync(CancellationToken cancellationToken)
        {
            try
            {
                JsonValue data = await LeagueRequests.GetForCurrentSessionAsync(api, session, ConfigPath, cancellationToken);
                if (ConfigResponseMapper.TryGetLeaguesEnabled(data, out bool enabled, out _))
                {
                    cache.Store(enabled);
                    return enabled ? LeagueFlagOutcome.Enabled : LeagueFlagOutcome.Disabled;
                }
            }
            catch (LeagueApiException)
            {
                // Falls through to the cached value.
            }

            return cache.TryGetEnabled(out bool cached)
                ? (cached ? LeagueFlagOutcome.Enabled : LeagueFlagOutcome.Disabled)
                : LeagueFlagOutcome.Unavailable;
        }
    }
}
