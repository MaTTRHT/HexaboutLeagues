namespace Hexabout.Leagues.Domain
{
    /// <summary>
    /// One player's standing on the league leaderboard. Values come from the provider;
    /// rank is not stored here because it is derived from the sort order.
    /// </summary>
    public readonly struct LeaderboardEntry
    {
        public readonly string PlayerId;
        public readonly string PlayerName;
        public readonly int Points;
        public readonly bool IsCurrentPlayer;

        public LeaderboardEntry(string playerId, string playerName, int points, bool isCurrentPlayer)
        {
            PlayerId = playerId;
            PlayerName = playerName;
            Points = points;
            IsCurrentPlayer = isCurrentPlayer;
        }
    }
}
