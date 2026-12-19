using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Compares two saved maps by content rather than by bytes. It drops the envelope's <c>createdAt</c> and
    /// <c>gameVersion</c>, keys chunks by contributor id, decodes each <c>payloadJson</c>, inlines
    /// <c>[SerializeReference]</c> records so their <c>rid</c> numbering doesn't matter, compares numbers as the
    /// floats the game stores, and treats a missing key as equal to its default (null, "", 0, false, []).
    /// </summary>
    internal static class CanonicalMapJson
    {
        private static readonly string[] IgnoredEnvelopeKeys = { "createdAt", "gameVersion" };

        /// <summary>Where the two maps differ, as "path: expected / actual" lines, at most <paramref name="limit"/>.</summary>
        public static List<string> Differences(string expectedJson, string actualJson, int limit = 10)
        {
            var differences = new List<string>();
            object expected = Envelope(expectedJson);
            object actual = Envelope(actualJson);

            // A chunk is there or not, even when its payload is empty.
            ICollection<string> expectedChunks = ChunkIds(expected);
            ICollection<string> actualChunks = ChunkIds(actual);
            differences.AddRange(expectedChunks.Except(actualChunks).Select(id => $"$.chunks.{id}: present / missing"));
            differences.AddRange(actualChunks.Except(expectedChunks).Select(id => $"$.chunks.{id}: missing / present"));

            Compare(expected, actual, "$", differences, limit);
            return differences;
        }

        private static object Envelope(string json)
        {
            var envelope = (Dictionary<string, object>)new Reader(json).ReadDocument();
            foreach (string key in IgnoredEnvelopeKeys)
                envelope.Remove(key);

            if (envelope.TryGetValue("chunks", out object chunks) && chunks is List<object> list)
            {
                envelope["chunks"] = list.Cast<Dictionary<string, object>>().ToDictionary(
                    chunk => (string)chunk["contributorId"],
                    chunk => chunk.TryGetValue("payloadJson", out object payload) && payload is string text && text.Length > 0
                        ? Payload(text)
                        : null);
            }

            return envelope;
        }

        private static ICollection<string> ChunkIds(object envelope) =>
            ((Dictionary<string, object>)envelope).TryGetValue("chunks", out object chunks) && chunks is Dictionary<string, object> byId
                ? byId.Keys
                : new List<string>();

        private static object Payload(string json)
        {
            object root = new Reader(json).ReadDocument();
            var table = new Dictionary<long, object>();
            if (root is Dictionary<string, object> map && map.TryGetValue("references", out object references))
            {
                map.Remove("references");
                if (references is Dictionary<string, object> referenceMap
                    && referenceMap.TryGetValue("RefIds", out object ids) && ids is List<object> records)
                {
                    foreach (Dictionary<string, object> record in records.Cast<Dictionary<string, object>>())
                        table[((Number)record["rid"]).AsLong] = record;
                }
            }

            return Inline(root, table, new HashSet<long>());
        }

        // A {"rid": n} node becomes its record's type and data; rid -2 is Unity's null reference.
        private static object Inline(object node, Dictionary<long, object> table, HashSet<long> resolving)
        {
            switch (node)
            {
                case List<object> list:
                    return list.Select(child => Inline(child, table, resolving)).ToList();
                case Dictionary<string, object> map when map.Count == 1 && map.TryGetValue("rid", out object rid) && rid is Number number:
                {
                    long id = number.AsLong;
                    if (!table.TryGetValue(id, out object referenced) || !resolving.Add(id))
                        return null;

                    var record = (Dictionary<string, object>)referenced;
                    var type = record.TryGetValue("type", out object typeNode) ? typeNode as Dictionary<string, object> : null;
                    var inlined = new Dictionary<string, object>
                    {
                        ["$type"] = type == null ? null : $"{type["ns"]}.{type["class"]}",
                        ["$data"] = Inline(record.TryGetValue("data", out object data) ? data : null, table, resolving),
                    };
                    resolving.Remove(id);
                    return inlined;
                }
                case Dictionary<string, object> map:
                    return map.ToDictionary(pair => pair.Key, pair => Inline(pair.Value, table, resolving));
                default:
                    return node;
            }
        }

        private static void Compare(object expected, object actual, string path, List<string> differences, int limit)
        {
            if (differences.Count >= limit)
                return;

            if (IsDefault(expected) && IsDefault(actual))
                return;

            switch (expected)
            {
                case Dictionary<string, object> expectedMap when actual is Dictionary<string, object> actualMap:
                    foreach (string key in expectedMap.Keys.Union(actualMap.Keys).OrderBy(key => key, System.StringComparer.Ordinal))
                    {
                        expectedMap.TryGetValue(key, out object expectedChild);
                        actualMap.TryGetValue(key, out object actualChild);
                        Compare(expectedChild, actualChild, $"{path}.{key}", differences, limit);
                    }

                    return;
                case List<object> expectedList when actual is List<object> actualList:
                    if (expectedList.Count != actualList.Count)
                    {
                        differences.Add($"{path}: {expectedList.Count} entries / {actualList.Count} entries");
                        return;
                    }

                    for (int i = 0; i < expectedList.Count; i++)
                        Compare(expectedList[i], actualList[i], $"{path}[{i}]", differences, limit);
                    return;
                case Number expectedNumber when actual is Number actualNumber:
                    if (!expectedNumber.SameStoredValue(actualNumber))
                        differences.Add($"{path}: {expectedNumber} / {actualNumber}");
                    return;
                default:
                    if (!Equals(expected, actual))
                        differences.Add($"{path}: {Describe(expected)} / {Describe(actual)}");
                    return;
            }
        }

        private static bool IsDefault(object node) => node switch
        {
            null => true,
            string text => text.Length == 0,
            bool flag => !flag,
            Number number => number.AsDouble == 0,
            List<object> list => list.Count == 0,
            Dictionary<string, object> map => map.Values.All(IsDefault),
            _ => false,
        };

        private static string Describe(object node) => node switch
        {
            null => "missing",
            string text => $"\"{(text.Length > 60 ? text.Substring(0, 60) + "…" : text)}\"",
            Dictionary<string, object> => "{…}",
            List<object> list => $"[{list.Count} entries]",
            _ => node.ToString(),
        };

        private sealed class Number
        {
            private readonly string _text;

            public Number(string text)
            {
                _text = text;
                AsDouble = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            public double AsDouble { get; }

            public long AsLong => (long)AsDouble;

            // The game reads every number into an int or a float, so two spellings of one float are the same value.
            public bool SameStoredValue(Number other)
            {
                if (long.TryParse(_text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long left)
                    && long.TryParse(other._text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long right))
                    return left == right;

                return (float)AsDouble == (float)other.AsDouble;
            }

            public override string ToString() => _text;
        }

        /// <summary>Just enough JSON for JsonUtility output: objects, arrays, strings, numbers, true, false, null.</summary>
        private sealed class Reader
        {
            private readonly string _json;
            private int _at;

            public Reader(string json) => _json = json;

            public object ReadDocument()
            {
                object value = ReadValue();
                SkipWhitespace();
                if (_at != _json.Length)
                    throw Error("trailing text");
                return value;
            }

            private object ReadValue()
            {
                SkipWhitespace();
                if (_at >= _json.Length)
                    throw Error("unexpected end");

                char next = _json[_at];
                switch (next)
                {
                    case '{':
                        return ReadObject();
                    case '[':
                        return ReadArray();
                    case '"':
                        return ReadString();
                    case 't':
                        return ReadWord("true", true);
                    case 'f':
                        return ReadWord("false", false);
                    case 'n':
                        return ReadWord("null", null);
                    default:
                        return ReadNumber();
                }
            }

            private Dictionary<string, object> ReadObject()
            {
                var map = new Dictionary<string, object>();
                _at++;
                SkipWhitespace();
                if (_json[_at] == '}')
                {
                    _at++;
                    return map;
                }

                while (true)
                {
                    SkipWhitespace();
                    string key = ReadString();
                    SkipWhitespace();
                    Expect(':');
                    map[key] = ReadValue();
                    SkipWhitespace();
                    if (_json[_at] == '}')
                    {
                        _at++;
                        return map;
                    }

                    Expect(',');
                }
            }

            private List<object> ReadArray()
            {
                var list = new List<object>();
                _at++;
                SkipWhitespace();
                if (_json[_at] == ']')
                {
                    _at++;
                    return list;
                }

                while (true)
                {
                    list.Add(ReadValue());
                    SkipWhitespace();
                    if (_json[_at] == ']')
                    {
                        _at++;
                        return list;
                    }

                    Expect(',');
                }
            }

            private string ReadString()
            {
                Expect('"');
                var text = new StringBuilder();
                while (_json[_at] != '"')
                {
                    char next = _json[_at++];
                    if (next != '\\')
                    {
                        text.Append(next);
                        continue;
                    }

                    char escaped = _json[_at++];
                    switch (escaped)
                    {
                        case 'n': text.Append('\n'); break;
                        case 't': text.Append('\t'); break;
                        case 'r': text.Append('\r'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'u':
                            text.Append((char)int.Parse(_json.Substring(_at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _at += 4;
                            break;
                        default: text.Append(escaped); break;
                    }
                }

                _at++;
                return text.ToString();
            }

            private Number ReadNumber()
            {
                int start = _at;
                while (_at < _json.Length && "+-.0123456789eE".IndexOf(_json[_at]) >= 0)
                    _at++;
                if (_at == start)
                    throw Error($"unexpected '{_json[_at]}'");
                return new Number(_json.Substring(start, _at - start));
            }

            private object ReadWord(string word, object value)
            {
                if (string.CompareOrdinal(_json, _at, word, 0, word.Length) != 0)
                    throw Error($"expected {word}");
                _at += word.Length;
                return value;
            }

            private void Expect(char expected)
            {
                if (_at >= _json.Length || _json[_at] != expected)
                    throw Error($"expected '{expected}'");
                _at++;
            }

            private void SkipWhitespace()
            {
                while (_at < _json.Length && char.IsWhiteSpace(_json[_at]))
                    _at++;
            }

            private System.FormatException Error(string message) => new($"JSON at {_at}: {message}");
        }
    }
}
