using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SDK_HD.KStruct.Mcp
{
    public sealed class RevitMcpRequest
    {
        public object Id { get; set; }
        public string Method { get; set; }
        public Dictionary<string, object> Params { get; set; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    }

    public static class RevitMcpJson
    {
        public static RevitMcpRequest ParseRequest(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("JSON request rỗng.");

            object parsed = Parse(json);
            var obj = parsed as Dictionary<string, object>;
            if (obj == null)
                throw new ArgumentException("JSON request phải là object.");

            var req = new RevitMcpRequest();
            if (obj.TryGetValue("id", out object idVal))
                req.Id = idVal;

            req.Method = GetString(obj, "method") ?? string.Empty;
            var p = GetDict(obj, "params");
            if (p != null)
                req.Params = new Dictionary<string, object>(p, StringComparer.OrdinalIgnoreCase);

            return req;
        }

        public static string SerializeResponse(object id, object result, string error)
        {
            var payload = new Dictionary<string, object>
            {
                ["id"] = id
            };
            if (!string.IsNullOrEmpty(error))
                payload["error"] = error;
            else
                payload["result"] = result;

            return Serialize(payload);
        }

        public static string GetString(Dictionary<string, object> dict, string key, string fallback = null)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || val == null)
                return fallback;
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        public static int GetInt(Dictionary<string, object> dict, string key, int fallback = 0)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || val == null)
                return fallback;
            if (val is int i) return i;
            if (val is long l) return (int)l;
            if (val is double d) return (int)Math.Round(d);
            return int.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out int parsed)
                ? parsed : fallback;
        }

        public static long? GetNullableLong(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || val == null)
                return null;
            if (val is long l) return l;
            if (val is int i) return i;
            if (val is double d) return (long)Math.Round(d);
            return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out long parsed)
                ? parsed : (long?)null;
        }

        public static double GetDouble(Dictionary<string, object> dict, string key, double fallback = 0.0)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || val == null)
                return fallback;
            if (val is double d) return d;
            if (val is long l) return l;
            if (val is int i) return i;
            return double.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed)
                ? parsed : fallback;
        }

        public static bool GetBool(Dictionary<string, object> dict, string key, bool fallback = false)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || val == null)
                return fallback;
            if (val is bool b) return b;
            return bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out bool parsed)
                ? parsed : fallback;
        }

        public static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val))
                return null;
            return val as Dictionary<string, object>;
        }

        public static List<long> GetLongList(Dictionary<string, object> dict, string key)
        {
            var result = new List<long>();
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || !(val is IEnumerable seq) || val is string)
                return result;

            foreach (object item in seq)
            {
                if (item == null) continue;
                if (item is long l) result.Add(l);
                else if (item is int i) result.Add(i);
                else if (item is double d) result.Add((long)Math.Round(d));
                else if (long.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out long parsed))
                    result.Add(parsed);
            }
            return result;
        }

        public static List<double> GetDoubleList(Dictionary<string, object> dict, string key)
        {
            var result = new List<double>();
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || !(val is IEnumerable seq) || val is string)
                return result;

            foreach (object item in seq)
            {
                if (item == null) continue;
                if (item is double d) result.Add(d);
                else if (item is long l) result.Add(l);
                else if (item is int i) result.Add(i);
                else if (double.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed))
                    result.Add(parsed);
            }
            return result;
        }

        public static List<Dictionary<string, object>> GetDictList(Dictionary<string, object> dict, string key)
        {
            var result = new List<Dictionary<string, object>>();
            if (dict == null || !TryGetIgnoreCase(dict, key, out object val) || !(val is IEnumerable seq) || val is string)
                return result;

            foreach (object item in seq)
            {
                if (item is Dictionary<string, object> d)
                    result.Add(d);
            }
            return result;
        }

        private static bool TryGetIgnoreCase(Dictionary<string, object> dict, string key, out object value)
        {
            if (dict.TryGetValue(key, out value))
                return true;
            foreach (var kv in dict)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            value = null;
            return false;
        }

        public static string Serialize(object value)
        {
            var sb = new StringBuilder(256);
            WriteValue(sb, value);
            return sb.ToString();
        }

        private static void WriteValue(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }
            if (value is string s)
            {
                WriteString(sb, s);
                return;
            }
            if (value is bool b)
            {
                sb.Append(b ? "true" : "false");
                return;
            }
            if (value is int || value is long || value is short || value is byte)
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }
            if (value is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) sb.Append("null");
                else sb.Append(d.ToString("0.####", CultureInfo.InvariantCulture));
                return;
            }
            if (value is float f)
            {
                if (float.IsNaN(f) || float.IsInfinity(f)) sb.Append("null");
                else sb.Append(f.ToString("0.####", CultureInfo.InvariantCulture));
                return;
            }
            if (value is decimal dec)
            {
                sb.Append(dec.ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (value is IDictionary dict)
            {
                sb.Append('{');
                bool first = true;
                foreach (DictionaryEntry entry in dict)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteString(sb, Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty);
                    sb.Append(':');
                    WriteValue(sb, entry.Value);
                }
                sb.Append('}');
                return;
            }
            if (value is IEnumerable seq)
            {
                sb.Append('[');
                bool first = true;
                foreach (object item in seq)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    WriteValue(sb, item);
                }
                sb.Append(']');
                return;
            }
            WriteString(sb, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        public static object Parse(string json)
        {
            var parser = new Parser(json);
            object value = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.IsEnd)
                throw new FormatException("Ký tự dư thừa sau JSON.");
            return value;
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _pos;

            public Parser(string s)
            {
                _s = s ?? string.Empty;
            }

            public bool IsEnd => _pos >= _s.Length;

            public void SkipWhitespace()
            {
                while (_pos < _s.Length && char.IsWhiteSpace(_s[_pos]))
                    _pos++;
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (IsEnd) throw new FormatException("JSON kết thúc đột ngột.");

                char c = _s[_pos];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                            return ParseNumber();
                        throw new FormatException($"Ký tự không hợp lệ '{c}' tại vị trí {_pos}.");
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                _pos++; // '{'
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (!IsEnd && _s[_pos] == '}')
                {
                    _pos++;
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (IsEnd || _s[_pos] != '"')
                        throw new FormatException($"Mong đợi key chuỗi tại vị trí {_pos}.");
                    string key = ParseString();
                    SkipWhitespace();
                    if (IsEnd || _s[_pos] != ':')
                        throw new FormatException($"Mong đợi ':' tại vị trí {_pos}.");
                    _pos++;
                    dict[key] = ParseValue();
                    SkipWhitespace();
                    if (IsEnd) throw new FormatException("Object chưa đóng '}'.");
                    if (_s[_pos] == '}')
                    {
                        _pos++;
                        return dict;
                    }
                    if (_s[_pos] != ',')
                        throw new FormatException($"Mong đợi ',' hoặc '}}' tại vị trí {_pos}.");
                    _pos++;
                }
            }

            private List<object> ParseArray()
            {
                _pos++; // '['
                var list = new List<object>();
                SkipWhitespace();
                if (!IsEnd && _s[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (IsEnd) throw new FormatException("Array chưa đóng ']'.");
                    if (_s[_pos] == ']')
                    {
                        _pos++;
                        return list;
                    }
                    if (_s[_pos] != ',')
                        throw new FormatException($"Mong đợi ',' hoặc ']' tại vị trí {_pos}.");
                    _pos++;
                }
            }

            private string ParseString()
            {
                _pos++; // '"'
                var sb = new StringBuilder();
                while (!IsEnd)
                {
                    char c = _s[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\')
                    {
                        if (IsEnd) throw new FormatException("Chuỗi escape chưa kết thúc.");
                        char esc = _s[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 > _s.Length)
                                    throw new FormatException("Escape \\u không hợp lệ.");
                                string hex = _s.Substring(_pos, 4);
                                _pos += 4;
                                sb.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                                break;
                            default:
                                throw new FormatException($"Escape '\\{esc}' không hợp lệ.");
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                throw new FormatException("Chuỗi JSON chưa đóng '\"'.");
            }

            private object ParseNumber()
            {
                int start = _pos;
                if (_s[_pos] == '-') _pos++;
                while (!IsEnd && char.IsDigit(_s[_pos])) _pos++;
                bool isFloat = false;
                if (!IsEnd && _s[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (!IsEnd && char.IsDigit(_s[_pos])) _pos++;
                }
                if (!IsEnd && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (!IsEnd && (_s[_pos] == '+' || _s[_pos] == '-')) _pos++;
                    while (!IsEnd && char.IsDigit(_s[_pos])) _pos++;
                }

                string token = _s.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                    return l;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    return d;
                throw new FormatException($"Số JSON không hợp lệ: {token}");
            }

            private void Expect(string literal)
            {
                if (_pos + literal.Length > _s.Length || string.CompareOrdinal(_s, _pos, literal, 0, literal.Length) != 0)
                    throw new FormatException($"Mong đợi '{literal}' tại vị trí {_pos}.");
                _pos += literal.Length;
            }
        }
    }
}
