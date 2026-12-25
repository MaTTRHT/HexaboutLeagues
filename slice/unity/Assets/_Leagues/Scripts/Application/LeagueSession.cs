using System;
using System.Threading;

namespace Hexabout.Leagues.Application
{
    /// <summary>
    /// The identity the client is sending as, and the lifetime of that sign-in (D19 session token).
    /// Signing out cancels every request started under the old identity, so a late response can
    /// never be applied, and nothing can be sent until a new identity exists.
    /// </summary>
    public sealed class LeagueSession
    {
        private CancellationTokenSource cts = new CancellationTokenSource();

        private LeagueSession(string playerId)
        {
            PlayerId = playerId;
        }

        /// <summary>The player ID sent as <c>X-Player-Id</c>; null while signed out.</summary>
        public string PlayerId { get; private set; }

        /// <summary>Increments on every identity change; a response is only valid for the version it was requested under.</summary>
        public int Version { get; private set; }

        public CancellationToken CancellationToken => cts.Token;

        public static LeagueSession SignedIn(string playerId)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("A player ID is required to sign in.", nameof(playerId));
            }

            return new LeagueSession(playerId);
        }

        /// <summary>True when a request started under <paramref name="version"/> may still be applied.</summary>
        public bool IsCurrent(int version)
        {
            return version == Version && !cts.IsCancellationRequested;
        }

        public void SignOut()
        {
            PlayerId = null;
            Version++;
            cts.Cancel();
            cts.Dispose();
            cts = new CancellationTokenSource();
        }

        /// <summary>Starts a new identity. Nothing from the previous session may be reused.</summary>
        public void SignIn(string playerId)
        {
            if (PlayerId != null)
            {
                SignOut();
            }

            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("A player ID is required to sign in.", nameof(playerId));
            }

            PlayerId = playerId;
        }
    }
}
