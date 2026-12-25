using System;
using Hexabout.Leagues.Infrastructure;
using NUnit.Framework;

namespace Hexabout.Leagues.Tests
{
    public class JsonParserTests
    {
        private const string ContractConfig =
            "{\"status\": \"success\", \"data\":{\"leaguesEnabled\": true,\"leagues\": { \"weekResetUtcDay\":1, \"lockHours\":3, \"clientCutoffHours\":2.5, \"retryCapSeconds\":300 }},\"message\": \"\"}";

        private const string ContractLeaderboardStart =
            "{\"status\":\"success\",\"data\":{\"leagueId\":\"L-1a2b\",\"tier\":\"Gold\",\"weekId\":\"2026-W52\",\"endsAtUtc\":\"2026-12-28T00:00:00Z\",\"lockUntilUtc\":null,\"myRow\":{\"playerId\":\"p-me\",\"name\":\"you\",\"points\":980,\"rank\":2,\"provisional\":false,\"movement\":\"up\"},\"rows\":[{\"playerId\":\"p-me\",\"name\":\"you\",\"points\":980,\"rank\":1,\"provisional\":false,\"movement\":\"up\"}],\"lastWeek\":{\"rank\":203,\"percentile\":4.8}},\"message\":\"\"}";

        [Test]
        public void ParsesContractConfig()
        {
            JsonValue root = JsonParser.Parse(ContractConfig);

            Assert.That(root.Member("status").String, Is.EqualTo("success"));
            JsonValue flag = root.Member("data").Member("leaguesEnabled");
            Assert.That(flag.Kind, Is.EqualTo(JsonKind.Bool));
            Assert.That(flag.Bool, Is.True);
            Assert.That(root.Member("data").Member("leagues").Member("clientCutoffHours").Number, Is.EqualTo(2.5d));
        }

        [Test]
        public void MissingFlagIsAbsentNotNullFalse()
        {
            JsonValue root = JsonParser.Parse("{\"status\":\"success\",\"data\":{\"leagues\":{}},\"message\":\"\"}");

            JsonValue flag = root.Member("data").Member("leaguesEnabled");

            Assert.That(flag, Is.Null);
            Assert.That(flag.TryGetInteger(out _), Is.False);
            Assert.That(flag.TryGetString(out _), Is.False);
        }

        [Test]
        public void ParsesContractLeaderboardIncludingNullField()
        {
            JsonValue data = JsonParser.Parse(ContractLeaderboardStart).Member("data");

            Assert.That(data.Member("leagueId").String, Is.EqualTo("L-1a2b"));
            Assert.That(data.Member("lockUntilUtc").Kind, Is.EqualTo(JsonKind.Null));
            Assert.That(data.Member("rows").Items.Count, Is.EqualTo(1));
            Assert.That(data.Member("rows").Items[0].Member("points").TryGetInteger(out int points), Is.True);
            Assert.That(points, Is.EqualTo(980));
            Assert.That(data.Member("lastWeek").Member("percentile").Number, Is.EqualTo(4.8d));
        }

        [Test]
        public void EmptyArrayStaysAnArray()
        {
            JsonValue rows = JsonParser.Parse("{\"rows\":[]}").Member("rows");

            Assert.That(rows.Kind, Is.EqualTo(JsonKind.Array));
            Assert.That(rows.Items, Is.Empty);
        }

        [Test]
        public void IntegerAccessRejectsFractionsStringsAndOverflow()
        {
            Assert.That(JsonParser.Parse("980.0").TryGetInteger(out _), Is.True);
            Assert.That(JsonParser.Parse("980.5").TryGetInteger(out _), Is.False);
            Assert.That(JsonParser.Parse("\"980\"").TryGetInteger(out _), Is.False);
            Assert.That(JsonParser.Parse("1e30").TryGetInteger(out _), Is.False);
            Assert.That(JsonParser.Parse("true").TryGetInteger(out _), Is.False);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("{\"a\":1} extra")]
        [TestCase("{\"a\":1")]
        [TestCase("{\"a\":1,\"a\":2}")]
        [TestCase("{a:1}")]
        [TestCase("{\"a\":tru}")]
        [TestCase("[1,]")]
        [TestCase("{\"a\":\"\\q\"}")]
        [TestCase("{\"a\":01}")]
        [TestCase("{\"a\":1e}")]
        [TestCase("{\"a\":.5}")]
        [TestCase("1e400")]
        public void RejectsMalformedJson(string text)
        {
            Assert.That(() => JsonParser.Parse(text), Throws.InstanceOf<FormatException>());
        }

        [Test]
        public void RejectsNullBody()
        {
            Assert.That(() => JsonParser.Parse(null), Throws.InstanceOf<FormatException>());
        }

        [Test]
        public void RejectsNestingBeyondTheLimit()
        {
            string text = new string('[', 100) + new string(']', 100);

            Assert.That(() => JsonParser.Parse(text), Throws.InstanceOf<FormatException>());
        }

        [Test]
        public void DecodesEscapes()
        {
            JsonValue name = JsonParser.Parse("{\"name\":\"Ann\\u00E9 \\\"A\\\"\\\\n\\n\"}").Member("name");

            Assert.That(name.String, Is.EqualTo("Ann\u00E9 \"A\"\\n\n"));
        }

        [Test]
        public void UnknownFieldsAreIgnored()
        {
            JsonValue root = JsonParser.Parse("{\"status\":\"success\",\"data\":{},\"message\":\"\",\"futureField\":{\"x\":[1,2]}}");

            Assert.That(root.Member("status").String, Is.EqualTo("success"));
            Assert.That(root.Member("futureField").Member("x").Items.Count, Is.EqualTo(2));
        }
    }
}
