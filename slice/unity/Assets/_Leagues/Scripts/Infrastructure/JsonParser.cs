using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Hexabout.Leagues.Infrastructure
{
    public enum JsonKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object
    }

    /// <summary>One node of a parsed JSON document. Typed access is explicit so a wrong shape is never read as a value.</summary>
    public sealed class JsonValue
    {
        public JsonKind Kind { get; }
        public bool Bool { get; }
        public double Number { get; }
        public string String { get; }
        public List<JsonValue> Items { get; }
        public Dictionary<string, JsonValue> Members { get; }

        private JsonValue(JsonKind kind, bool bit, double number, string text, List<JsonValue> items, Dictionary<string, JsonValue> members)
        {
            Kind = kind;
            Bool = bit;
            Number = number;
            String = text;
            Items = items;
            Members = members;
        }

        public static JsonValue NullValue() => new JsonValue(JsonKind.Null, false, 0d, null, null, null);
        public static JsonValue BoolValue(bool value) => new JsonValue(JsonKind.Bool, value, 0d, null, null, null);
        public static JsonValue NumberValue(double value) => new JsonValue(JsonKind.Number, false, value, null, null, null);
        public static JsonValue StringValue(string value) => new JsonValue(JsonKind.String, false, 0d, value, null, null);
        public static JsonValue ArrayValue(List<JsonValue> items) => new JsonValue(JsonKind.Array, false, 0d, null, items, null);
        public static JsonValue ObjectValue(Dictionary<string, JsonValue> members) => new JsonValue(JsonKind.Object, false, 0d, null, null, members);

    }

    /// <summary>
    /// Typed access to JSON nodes. Null-safe: an absent member reads as "not present", so following
    /// a missing field never throws and can never be mistaken for a value.
    /// </summary>
    public static class JsonValueAccess
    {
        /// <summary>Member of an object node; null when this is not an object or the member is absent.</summary>
        public static JsonValue Member(this JsonValue node, string name)
        {
            return node != null && node.Kind == JsonKind.Object && node.Members.TryGetValue(name, out JsonValue value) ? value : null;
        }

        /// <summary>True only for a whole number inside the Int32 range (980.0 passes, 980.5 does not).</summary>
        public static bool TryGetInteger(this JsonValue node, out int value)
        {
            value = 0;
            if (node == null || node.Kind != JsonKind.Number || node.Number != Math.Floor(node.Number) || node.Number < int.MinValue || node.Number > int.MaxValue)
            {
                return false;
            }

            value = (int)node.Number;
            return true;
        }

        /// <summary>True only for a string node.</summary>
        public static bool TryGetString(this JsonValue node, out string value)
        {
            value = node != null && node.Kind == JsonKind.String ? node.String : null;
            return node != null && node.Kind == JsonKind.String;
        }
    }

    internal sealed class JsonFormatException : FormatException
    {
        public JsonFormatException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Small strict JSON reader. Strictness is the point: a missing field, a wrong type or trailing
    /// junk is an error, so the flag cannot be read as "off" when it was simply absent.
    /// </summary>
    public sealed class JsonParser
    {
        private const int MaxDepth = 64;

        public static JsonValue Parse(string text)
        {
            if (text == null)
            {
                throw new JsonFormatException("The response body is empty.");
            }

            var parser = new JsonParser(text);
            parser.SkipWhitespace();
            JsonValue value = parser.ParseValue(0);
            parser.SkipWhitespace();
            if (parser.index != text.Length)
            {
                throw new JsonFormatException("Unexpected characters after the JSON value.");
            }

            return value;
        }

        private readonly string text;
        private int index;

        private JsonParser(string text)
        {
            this.text = text;
        }

        private char Current => text[index];

        private void SkipWhitespace()
        {
            while (index < text.Length && (text[index] == ' ' || text[index] == '\t' || text[index] == '\n' || text[index] == '\r'))
            {
                index++;
            }
        }

        private JsonValue ParseValue(int depth)
        {
            if (depth > MaxDepth)
            {
                throw new JsonFormatException("JSON is nested too deeply.");
            }

            if (index >= text.Length)
            {
                throw new JsonFormatException("JSON ended where a value was expected.");
            }

            switch (text[index])
            {
                case '{':
                    return ParseObject(depth);
                case '[':
                    return ParseArray(depth);
                case '"':
                    return JsonValue.StringValue(ParseString());
                case 't':
                    Expect("true");
                    return JsonValue.BoolValue(true);
                case 'f':
                    Expect("false");
                    return JsonValue.BoolValue(false);
                case 'n':
                    Expect("null");
                    return JsonValue.NullValue();
                default:
                    return JsonValue.NumberValue(ParseNumber());
            }
        }

        private void Expect(string literal)
        {
            if (string.CompareOrdinal(text, index, literal, 0, literal.Length) != 0)
            {
                throw new JsonFormatException("Invalid JSON literal.");
            }

            index += literal.Length;
        }

        private string ParseString()
        {
            index++; // opening quote
            var builder = new StringBuilder();
            while (true)
            {
                if (index >= text.Length)
                {
                    throw new JsonFormatException("Unterminated JSON string.");
                }

                char c = text[index++];
                if (c == '"')
                {
                    return builder.ToString();
                }

                if (c < 0x20)
                {
                    throw new JsonFormatException("Unescaped control character in JSON string.");
                }

                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                if (index >= text.Length)
                {
                    throw new JsonFormatException("Unterminated JSON escape.");
                }

                char escape = text[index++];
                switch (escape)
                {
                    case '"':
                    case '\\':
                    case '/':
                        builder.Append(escape);
                        break;
                    case 'b':
                        builder.Append('\b');
                        break;
                    case 'f':
                        builder.Append('\f');
                        break;
                    case 'n':
                        builder.Append('\n');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case 't':
                        builder.Append('\t');
                        break;
                    case 'u':
                        builder.Append((char)ParseHex4());
                        break;
                    default:
                        throw new JsonFormatException("Invalid JSON escape.");
                }
            }
        }

        private int ParseHex4()
        {
            if (index + 4 > text.Length)
            {
                throw new JsonFormatException("Invalid JSON unicode escape.");
            }

            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                char c = text[index++];
                int digit = c >= '0' && c <= '9' ? c - '0'
                    : c >= 'a' && c <= 'f' ? c - 'a' + 10
                    : c >= 'A' && c <= 'F' ? c - 'A' + 10
                    : -1;
                if (digit < 0)
                {
                    throw new JsonFormatException("Invalid JSON unicode escape.");
                }

                value = value * 16 + digit;
            }

            return value;
        }

        private double ParseNumber()
        {
            int start = index;
            if (Current == '-')
            {
                index++;
            }

            if (index >= text.Length)
            {
                throw new JsonFormatException("Invalid JSON number.");
            }

            if (Current == '0')
            {
                index++; // a leading zero may not be followed by another digit
            }
            else
            {
                ReadDigits();
            }

            if (index < text.Length && Current == '.')
            {
                index++;
                ReadDigits();
            }

            if (index < text.Length && (Current == 'e' || Current == 'E'))
            {
                index++;
                if (index < text.Length && (Current == '+' || Current == '-'))
                {
                    index++;
                }

                ReadDigits();
            }

            string token = text.Substring(start, index - start);
            if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value) || double.IsNaN(value))
            {
                throw new JsonFormatException("Invalid JSON number.");
            }

            return value;
        }

        private void ReadDigits()
        {
            int digitStart = index;
            while (index < text.Length && text[index] >= '0' && text[index] <= '9')
            {
                index++;
            }

            if (index == digitStart)
            {
                throw new JsonFormatException("Invalid JSON number.");
            }
        }

        private JsonValue ParseObject(int depth)
        {
            index++; // '{'
            var members = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            SkipWhitespace();
            if (index >= text.Length)
            {
                throw new JsonFormatException("Unterminated JSON object.");
            }

            if (Current == '}')
            {
                index++;
                return JsonValue.ObjectValue(members);
            }

            while (true)
            {
                SkipWhitespace();
                if (index >= text.Length || Current != '"')
                {
                    throw new JsonFormatException("Expected a string key in JSON object.");
                }

                string key = ParseString();
                if (members.ContainsKey(key))
                {
                    throw new JsonFormatException("Duplicate key in JSON object.");
                }

                SkipWhitespace();
                if (index >= text.Length || Current != ':')
                {
                    throw new JsonFormatException("Expected ':' in JSON object.");
                }

                index++;
                SkipWhitespace();
                members.Add(key, ParseValue(depth + 1));
                SkipWhitespace();
                if (index >= text.Length)
                {
                    throw new JsonFormatException("Unterminated JSON object.");
                }

                if (Current == ',')
                {
                    index++;
                    continue;
                }

                if (Current == '}')
                {
                    index++;
                    return JsonValue.ObjectValue(members);
                }

                throw new JsonFormatException("Expected ',' or '}' in JSON object.");
            }
        }

        private JsonValue ParseArray(int depth)
        {
            index++; // '['
            var items = new List<JsonValue>();
            SkipWhitespace();
            if (index < text.Length && Current == ']')
            {
                index++;
                return JsonValue.ArrayValue(items);
            }

            while (true)
            {
                SkipWhitespace();
                items.Add(ParseValue(depth + 1));
                SkipWhitespace();
                if (index >= text.Length)
                {
                    throw new JsonFormatException("Unterminated JSON array.");
                }

                if (Current == ',')
                {
                    index++;
                    continue;
                }

                if (Current == ']')
                {
                    index++;
                    return JsonValue.ArrayValue(items);
                }

                throw new JsonFormatException("Expected ',' or ']' in JSON array.");
            }
        }
    }
}
