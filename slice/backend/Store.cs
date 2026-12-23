namespace HexaboutLeagues.Stub;

using System.Globalization;

/// <summary>States of a reported match claim, mirroring the API contract.</summary>
public enum ReportState
{
    Provisional,
    Confirmed,
    AlreadyRecorded,
    Conflict,
    RejectedLate,
    Rejected,
}

public sealed record ReportResult(
    ReportState State,
    int PointsAwarded,
    int LeaguePoints,
    string PlayerId,
    string MatchId);

public sealed record LeaderboardRow(
    string PlayerId,
    string Name,
    int Points,
    int Rank,
    bool Provisional,
    string Movement);

public sealed record LastWeekResult(int Rank, double Percentile);

public sealed record LeaderboardPayload(
    string LeagueId,
    string Tier,
    string WeekId,
    DateTime EndsAtUtc,
    DateTime? LockUntilUtc,
    LeaderboardRow MyRow,
    IReadOnlyList<LeaderboardRow> Rows,
    LastWeekResult LastWeek);

/// <summary>
/// In-memory league state with a fixed seed of 50 players (D21).
/// Test double only — the real server design lives in DESIGN.md; this proves client behavior,
/// not production anti-cheat.
/// </summary>
public sealed class LeagueStore
{
    public const int LeagueSize = 50;
    public const int WinPoints = 3;

    /// <summary>A report whose match started earlier than this is rejected as late (simulates the D5 cutoff).</summary>
    public static readonly TimeSpan LateThreshold = TimeSpan.FromHours(6);

    private sealed class Member
    {
        public required string Id;
        public required string Name;
        public int Points;
        public int? LastRank;
        public HashSet<string> ProvisionalMatches = new(StringComparer.Ordinal);
    }

    private sealed class Match
    {
        public required string Id;
        public List<(string PlayerId, ClaimOutcome Outcome)> Claims = new();
        /// <summary>"pending" | "confirmed" | "conflict"</summary>
        public string State = "pending";
    }

    private sealed class League
    {
        public required string Id;
        public string Tier = "Bronze";
        public List<Member> Members = new();
    }

    private enum ClaimOutcome { Win, Loss }

    private sealed class PlayerIndex
    {
        public required Member Member;
        public required League League;
    }

    private readonly object _lock = new();
    private readonly Dictionary<string, PlayerIndex> _players = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Match> _matches = new(StringComparer.Ordinal);
    private readonly List<League> _leagues = new();
    private int _nextLeagueNumber = 1;

    private static readonly string[] BotNamePrefixes =
    [
        "Mira", "Sam", "Ari", "Noa", "Kit", "Lux", "Rin", "Ovi", "Pax", "Zed",
        "Uma", "Tam", "Ivy", "Jax", "Koa", "Lea", "Max", "Nia", "Otto", "Pia",
    ];

    public LeagueStore() => CreateLeague(seedBots: LeagueSize - 1);

    /// <summary>Leagues seeded so far (for the banner).</summary>
    public int LeagueCount { get { lock (_lock) return _leagues.Count; } }

    /// <summary>All league members, seeded bots included (for the banner).</summary>
    public int MemberCount { get { lock (_lock) return _leagues.Sum(l => l.Members.Count); } }

    /// <summary>
    /// Records a match claim. The server owns all scoring; the request never carries points (ADR-0001/0002).
    /// Dedup key: (matchId, playerId) — a repeat returns <see cref="ReportState.AlreadyRecorded"/> and changes nothing.
    /// </summary>
    public ReportResult Report(string matchId, string playerId, string claimedOutcome, DateTime? startedAtUtc, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(matchId) ||
            !TryParseOutcome(claimedOutcome, out var outcome) ||
            startedAtUtc is null || startedAtUtc.Value == default)
        {
            return new ReportResult(ReportState.Rejected, 0, LeaguePointsOf(playerId), playerId, matchId);
        }

        if (now - startedAtUtc.Value > LateThreshold)
        {
            EnsurePlayer(playerId);
            return new ReportResult(ReportState.RejectedLate, 0, LeaguePointsOf(playerId), playerId, matchId);
        }

        lock (_lock)
        {
            var member = EnsurePlayer(playerId).Member;

            if (!_matches.TryGetValue(matchId, out var match))
            {
                match = new Match { Id = matchId };
                _matches[matchId] = match;
            }

            // Idempotency: same (matchId, playerId) is a success and never counted again.
            if (match.Claims.Any(c => c.PlayerId == playerId))
            {
                return new ReportResult(ReportState.AlreadyRecorded, 0, member.Points, playerId, matchId);
            }

            // A match belongs to exactly two claimants; a third is invalid.
            if (match.Claims.Count >= 2)
            {
                return new ReportResult(ReportState.Rejected, 0, member.Points, playerId, matchId);
            }

            var prior = match.Claims.Count == 1 ? match.Claims[0] : default;
            match.Claims.Add((playerId, outcome));

            if (prior.PlayerId is null)
            {
                // First claim: provisional points at once (D1), so the player sees the board move.
                return ApplyProvisional(member, match, outcome, playerId);
            }

            var pair = (First: prior.Outcome, Second: outcome);
            if (pair is (First: ClaimOutcome.Win, Second: ClaimOutcome.Loss)
                     or (First: ClaimOutcome.Loss, Second: ClaimOutcome.Win))
            {
                // Claims agree: confirm the match, pay the winner (their provisional points already landed).
                match.State = "confirmed";
                ConfirmBoth(match);
                var requesterPoints = outcome == ClaimOutcome.Win ? WinPoints : 0;
                return new ReportResult(ReportState.Confirmed, requesterPoints, member.Points, playerId, matchId);
            }

            // Conflicting claims: never scored (D2) — revert the first claimer's provisional points.
            match.State = "conflict";
            RevertProvisional(match);
            return new ReportResult(ReportState.Conflict, 0, member.Points, playerId, matchId);
        }
    }

    public LeaderboardPayload GetLeaderboard(string playerId, DateTime now)
    {
        lock (_lock)
        {
            var index = EnsurePlayer(playerId);
            var league = index.League;

            var ordered = league.Members
                .OrderByDescending(m => m.Points)
                .ThenBy(m => m.Name, StringComparer.Ordinal)
                .ToList();

            var rows = new List<LeaderboardRow>(ordered.Count);
            for (var i = 0; i < ordered.Count; i++)
            {
                var m = ordered[i];
                var movement = m.LastRank is int previous && previous != i + 1
                    ? (i + 1 < previous ? "up" : "down")
                    : "same";
                m.LastRank = i + 1;
                rows.Add(new LeaderboardRow(m.Id, m.Name, m.Points, i + 1, m.ProvisionalMatches.Count > 0, movement));
            }

            var my = rows.Single(r => r.PlayerId == playerId);
            return new LeaderboardPayload(
                league.Id,
                league.Tier,
                WeekId(now),
                EndsAtUtc(now),
                null,
                my,
                rows,
                FakeLastWeek(playerId));
        }
    }

    // ---- internals ----

    private ReportResult ApplyProvisional(Member member, Match match, ClaimOutcome outcome, string playerId)
    {
        var awarded = outcome == ClaimOutcome.Win ? WinPoints : 0;
        member.Points += awarded;
        member.ProvisionalMatches.Add(match.Id);
        return new ReportResult(ReportState.Provisional, awarded, member.Points, playerId, match.Id);
    }

    private void ConfirmBoth(Match match)
    {
        foreach (var (pid, _) in match.Claims)
        {
            if (_players.TryGetValue(pid, out var index))
                index.Member.ProvisionalMatches.Remove(match.Id);
        }
    }

    private void RevertProvisional(Match match)
    {
        var (firstPlayer, firstOutcome) = match.Claims[0];
        if (firstOutcome != ClaimOutcome.Win) return;
        if (_players.TryGetValue(firstPlayer, out var index))
        {
            index.Member.Points -= WinPoints;
            index.Member.ProvisionalMatches.Remove(match.Id);
        }
    }

    private PlayerIndex EnsurePlayer(string playerId)
    {
        if (_players.TryGetValue(playerId, out var existing)) return existing;

        var league = _leagues.FirstOrDefault(l => l.Members.Count < LeagueSize)
                     ?? CreateLeague(seedBots: LeagueSize - 1);
        var member = new Member { Id = playerId, Name = playerName(playerId) };
        league.Members.Add(member);
        var index = new PlayerIndex { Member = member, League = league };
        _players[playerId] = index;
        return index;
    }

    private League CreateLeague(int seedBots)
    {
        var league = new League { Id = $"L-{_nextLeagueNumber:0000}" };
        _nextLeagueNumber++;
        for (var i = 0; i < seedBots; i++)
        {
            var bot = new Member
            {
                Id = $"bot-{league.Id}-{i:00}",
                Name = $"{BotNamePrefixes[i % BotNamePrefixes.Length]}{100 + i}",
                Points = 900 - (i * 18), // fixed deterministic spread: 900 down to 36
            };
            league.Members.Add(bot);
        }
        _leagues.Add(league);
        return league;
    }

    private int LeaguePointsOf(string playerId)
    {
        lock (_lock)
        {
            return _players.TryGetValue(playerId, out var index) ? index.Member.Points : 0;
        }
    }

    private static string playerName(string playerId) =>
        playerId.Length <= 12 ? playerId : playerId[..12];

    private static bool TryParseOutcome(string? raw, out ClaimOutcome outcome)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "win": outcome = ClaimOutcome.Win; return true;
            case "loss": outcome = ClaimOutcome.Loss; return true;
            default: outcome = ClaimOutcome.Win; return false;
        }
    }

    private static string WeekId(DateTime utcNow)
    {
        var iso = ISOWeek.GetYear(utcNow);
        var week = ISOWeek.GetWeekOfYear(utcNow);
        return $"{iso}-W{week:00}";
    }

    private static DateTime EndsAtUtc(DateTime utcNow)
    {
        var today = utcNow.Date;
        var daysUntilMonday = ((int)DayOfWeek.Monday - (int)today.DayOfWeek + 7) % 7;
        var nextMonday = daysUntilMonday == 0 ? today.AddDays(7) : today.AddDays(daysUntilMonday);
        return DateTime.SpecifyKind(nextMonday, DateTimeKind.Utc);
    }

    /// <summary>Fake deterministic "previous week global result" (D9) — placeholder data, not computed standings.</summary>
    private static LastWeekResult FakeLastWeek(string playerId)
    {
        var hash = Math.Abs(string.GetHashCode(playerId, StringComparison.Ordinal));
        var rank = 100 + hash % 400;
        var percentile = Math.Round(rank / 1500.0 * 100.0, 1);
        return new LastWeekResult(rank, percentile);
    }
}
