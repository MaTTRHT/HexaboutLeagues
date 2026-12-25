using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hexabout.Leagues.Application;
using Hexabout.Leagues.Domain;

namespace Hexabout.Leagues.Infrastructure
{
    /// <summary>
    /// Validates the leaderboard <c>data</c> node against the contract before anything reaches the
    /// presenter. A response for another player is rejected: the client must never show or act on
    /// a board that does not belong to the identity it sent.
    /// </summary>
    public static class LeaderboardResponseMapper
    {
        public const int MaxRows = 50;

        public static bool TryMap(JsonValue data, string playerId, out IReadOnlyList<LeaderboardEntry> entries, out string error)
        {
            entries = null;
            error = null;

            if (data == null || data.Kind != JsonKind.Object)
            {
                error = "Leaderboard data is not an object.";
                return false;
            }

            if (!data.Member("leagueId").TryGetString(out string leagueId) || string.IsNullOrEmpty(leagueId))
            {
                error = "leagueId is missing.";
                return false;
            }

            JsonValue rowsNode = data.Member("rows");
            if (rowsNode == null || rowsNode.Kind != JsonKind.Array)
            {
                error = "rows is missing or not an array.";
                return false;
            }

            if (rowsNode.Items.Count > MaxRows)
            {
                error = "rows exceeds the maximum of " + MaxRows + ".";
                return false;
            }

            var rows = new List<LeaderboardEntry>(rowsNode.Items.Count);
            string currentId = null;

            for (int i = 0; i < rowsNode.Items.Count; i++)
            {
                if (!TryMapRow(rowsNode.Items[i], out string rowId, out string name, out int points, out error))
                {
                    error = "rows[" + i + "]: " + error;
                    return false;
                }

                // The contract promises rank 1..N ascending; anything else is not the documented shape.
                if (rowsNode.Items[i].Member("rank").TryGetInteger(out int rank) && rank != i + 1)
                {
                    error = "rows[" + i + "] has rank " + rank + "; expected " + (i + 1) + ".";
                    return false;
                }

                if (rowId == playerId)
                {
                    currentId = rowId;
                }

                rows.Add(new LeaderboardEntry(rowId, name, points, rowId == playerId));
            }

            // Empty board: the league has not started. No rows, and nothing to verify identity against.
            if (rows.Count == 0)
            {
                entries = rows;
                return true;
            }

            JsonValue myRow = data.Member("myRow");
            if (myRow == null || myRow.Kind != JsonKind.Object || !myRow.Member("playerId").TryGetString(out string myId) || myId != playerId)
            {
                error = "myRow does not belong to the requesting player.";
                return false;
            }

            if (currentId == null)
            {
                error = "rows does not contain the current player.";
                return false;
            }

            entries = rows;
            return true;
        }

        private static bool TryMapRow(JsonValue row, out string playerId, out string name, out int points, out string error)
        {
            playerId = null;
            name = null;
            points = 0;
            error = null;

            if (row == null || row.Kind != JsonKind.Object)
            {
                error = "row is not an object.";
                return false;
            }

            if (!row.Member("playerId").TryGetString(out playerId) || string.IsNullOrEmpty(playerId))
            {
                error = "playerId is missing.";
                return false;
            }

            // A name is shown in a fixed-width column; an absent one falls back to the id.
            row.Member("name").TryGetString(out name);
            if (string.IsNullOrEmpty(name))
            {
                name = playerId;
            }

            if (!row.Member("points").TryGetInteger(out points))
            {
                error = "points is missing or not a whole number.";
                return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Leaderboard source over the Leagues API. The request runs under both the screen token and
    /// the session token; a response that outlives either is discarded, never rendered.
    /// </summary>
    public sealed class HttpLeaderboardProvider : ILeaderboardProvider
    {
        public const string LeaderboardPath = "/v1/leagues/me/leaderboard";
        private const string InvalidResponseMessage = "The server sent an unexpected response. Retry.";

        private readonly ILeagueApi api;
        private readonly LeagueSession session;

        public HttpLeaderboardProvider(ILeagueApi api, LeagueSession session)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            this.session = session ?? throw new ArgumentNullException(nameof(session));
        }

        public async Task<LeaderboardResult> LoadAsync(CancellationToken cancellationToken)
        {
            JsonValue data;
            try
            {
                data = await LeagueRequests.GetForCurrentSessionAsync(api, session, LeaderboardPath, cancellationToken);
            }
            catch (LeagueApiException e)
            {
                return LeaderboardResult.Failure(e.Message);
            }

            if (!LeaderboardResponseMapper.TryMap(data, session.PlayerId, out IReadOnlyList<LeaderboardEntry> entries, out string error))
            {
                return LeaderboardResult.Failure(InvalidResponseMessage);
            }

            return LeaderboardResult.Success(entries);
        }
    }

    internal static class LeagueRequests
    {
        /// <summary>
        /// GET under the caller's token linked with the session token. Throws
        /// <see cref="OperationCanceledException"/> when either ends, or when the identity changed
        /// while the request was in flight.
        /// </summary>
        public static async Task<JsonValue> GetForCurrentSessionAsync(ILeagueApi api, LeagueSession session, string path, CancellationToken cancellationToken)
        {
            int sessionVersion = session.Version;
            JsonValue data;
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, session.CancellationToken))
            {
                data = await api.GetAsync(path, linked.Token);
            }

            if (!session.IsCurrent(sessionVersion))
            {
                throw new OperationCanceledException("The session changed while the request was in flight.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return data;
        }

        /// <summary>POST under the caller's token linked with the session token; same cancellation rules as the GET.</summary>
        public static async Task<LeagueApiResponse> PostForCurrentSessionAsync(ILeagueApi api, LeagueSession session, string path, string jsonBody, CancellationToken cancellationToken)
        {
            int sessionVersion = session.Version;
            LeagueApiResponse response;
            using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, session.CancellationToken))
            {
                response = await api.PostAsync(path, jsonBody, linked.Token);
            }

            if (!session.IsCurrent(sessionVersion))
            {
                throw new OperationCanceledException("The session changed while the request was in flight.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            return response;
        }
    }
}
