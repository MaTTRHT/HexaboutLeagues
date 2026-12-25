using System.Collections.Generic;
using Hexabout.Leagues.Domain;
using Hexabout.Leagues.Infrastructure;
using NUnit.Framework;

namespace Hexabout.Leagues.Tests
{
    public class LeaderboardResponseMapperTests
    {
        private const string PlayerId = "p-me";

        private static string Row(string id, int points, int rank, string extra = "")
        {
            return "{\"playerId\":\"" + id + "\",\"name\":\"n-" + id + "\",\"points\":" + points + ",\"rank\":" + rank + ",\"provisional\":false,\"movement\":\"same\"" + extra + "}";
        }

        private static string Board(string myRow, string rows, string leagueId = "\"L-1a2b\"")
        {
            return "{\"leagueId\":" + leagueId + ",\"tier\":\"Gold\",\"myRow\":" + myRow + ",\"rows\":[" + rows + "],\"lastWeek\":{\"rank\":203,\"percentile\":4.8}}";
        }

        private static string MyRow(string id = PlayerId)
        {
            return "{\"playerId\":\"" + id + "\",\"name\":\"you\",\"points\":10,\"rank\":2}";
        }

        private static bool Map(string json, out IReadOnlyList<LeaderboardEntry> entries, out string error, string playerId = PlayerId)
        {
            return LeaderboardResponseMapper.TryMap(JsonParser.Parse(json), playerId, out entries, out error);
        }

        [Test]
        public void MapsRowsAndFlagsOnlyTheCurrentPlayer()
        {
            bool ok = Map(Board(MyRow(), Row("p-other", 20, 1) + "," + Row(PlayerId, 10, 2)), out IReadOnlyList<LeaderboardEntry> entries, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(entries.Count, Is.EqualTo(2));
            Assert.That(entries[0].PlayerId, Is.EqualTo("p-other"));
            Assert.That(entries[0].IsCurrentPlayer, Is.False);
            Assert.That(entries[1].PlayerId, Is.EqualTo(PlayerId));
            Assert.That(entries[1].IsCurrentPlayer, Is.True);
            Assert.That(entries[1].Points, Is.EqualTo(10));
            Assert.That(entries[1].PlayerName, Is.EqualTo("n-p-me"));
        }

        [Test]
        public void EmptyBoardIsSuccessWithNoRows()
        {
            bool ok = Map(Board("null", ""), out IReadOnlyList<LeaderboardEntry> entries, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(entries, Is.Empty);
        }

        [Test]
        public void RejectsBoardForAnotherPlayer()
        {
            Assert.That(Map(Board(MyRow("p-other"), Row("p-other", 20, 1) + "," + Row("p-other2", 10, 2)), out _, out string error), Is.False);
            Assert.That(error, Does.Contain("requesting player"));
        }

        [Test]
        public void RejectsBoardMissingTheCurrentPlayerFromRows()
        {
            Assert.That(Map(Board(MyRow(), Row("p-other", 20, 1)), out _, out string error), Is.False);
            Assert.That(error, Does.Contain("does not contain"));
        }

        [Test]
        public void RejectsMissingMyRowOnPopulatedBoard()
        {
            Assert.That(Map(Board("null", Row(PlayerId, 10, 1)), out _, out _), Is.False);
            Assert.That(Map("{\"leagueId\":\"L\",\"rows\":[" + Row(PlayerId, 10, 1) + "]}", out _, out _), Is.False);
        }

        [TestCase("{\"rows\":[]}")]
        [TestCase("{\"leagueId\":\"\",\"rows\":[]}")]
        [TestCase("{\"leagueId\":\"L\"}")]
        [TestCase("{\"leagueId\":\"L\",\"rows\":null}")]
        [TestCase("{\"leagueId\":\"L\",\"rows\":{}}")]
        public void RejectsMissingOrNullTopLevelFields(string json)
        {
            Assert.That(Map(json, out _, out _), Is.False);
        }

        [TestCase("[1]")]
        [TestCase("\"text\"")]
        [TestCase("null")]
        [TestCase("true")]
        public void RejectsDataThatIsNotAnObject(string json)
        {
            Assert.That(LeaderboardResponseMapper.TryMap(JsonParser.Parse(json), PlayerId, out _, out _), Is.False);
        }

        [TestCase("{\"playerId\":\"\",\"points\":1,\"rank\":1}")]
        [TestCase("{\"playerId\":\"p-x\",\"points\":\"1\",\"rank\":1}")]
        [TestCase("{\"playerId\":\"p-x\",\"points\":1.5,\"rank\":1}")]
        [TestCase("{\"playerId\":\"p-x\",\"rank\":1}")]
        [TestCase("{\"points\":1,\"rank\":1}")]
        [TestCase("42")]
        [TestCase("null")]
        [TestCase("\"row\"")]
        public void RejectsMalformedRow(string row)
        {
            string json = "{\"leagueId\":\"L\",\"myRow\":" + MyRow() + ",\"rows\":[" + row + "]}";

            Assert.That(Map(json, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("rows[0]"));
        }

        [Test]
        public void BlankNameFallsBackToPlayerId()
        {
            string row = Row(PlayerId, 10, 1).Replace("\"name\":\"n-p-me\"", "\"name\":\"\"");
            bool ok = Map(Board(MyRow(), row), out IReadOnlyList<LeaderboardEntry> entries, out string error);

            Assert.That(ok, Is.True, error);
            Assert.That(entries[0].PlayerName, Is.EqualTo(PlayerId));
        }

        [Test]
        public void RejectsMoreThanFiftyRows()
        {
            var rows = new List<string>();
            for (int i = 0; i < 51; i++)
            {
                rows.Add(Row(i == 0 ? PlayerId : "p-" + i, 100 - i, i + 1));
            }

            Assert.That(Map(Board(MyRow(), string.Join(",", rows)), out _, out string error), Is.False);
            Assert.That(error, Does.Contain("50"));

            rows.RemoveAt(50);
            Assert.That(Map(Board(MyRow(), string.Join(",", rows)), out IReadOnlyList<LeaderboardEntry> entries, out string error2), Is.True, error2);
            Assert.That(entries.Count, Is.EqualTo(50));
        }

        [Test]
        public void RejectsRanksNotAscendingFromOne()
        {
            Assert.That(Map(Board(MyRow(), Row("p-other", 20, 1) + "," + Row(PlayerId, 10, 3)), out _, out string error), Is.False);
            Assert.That(error, Does.Contain("rank 3"));
        }

        [Test]
        public void UnknownFieldsAreIgnored()
        {
            bool ok = Map(Board(MyRow(), Row(PlayerId, 10, 1, ",\"futureField\":{\"a\":[1]}")), out _, out string error);

            Assert.That(ok, Is.True, error);
        }
    }
}
