using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FE.Core.Config
{
    /// <summary>
    /// Zero-dependency recursive-descent JSON reader for FE.Core (noEngineReferences: true).
    /// </summary>
    public static class ConfigJsonReader
    {
        public static List<Dictionary<string, object>> ParseRowArray(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<Dictionary<string, object>>();
            }

            Parser parser = new Parser(json);
            object root = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.IsAtEnd)
            {
                throw new FormatException("Unexpected trailing characters in config JSON.");
            }

            if (!(root is List<object> list))
            {
                throw new FormatException("Config JSON root must be a JSON array.");
            }

            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Dictionary<string, object> dict))
                {
                    throw new FormatException("Config JSON array element at index " + i + " must be a JSON object.");
                }

                rows.Add(dict);
            }

            return rows;
        }

        public static int ReadInt(Dictionary<string, object> row, string key)
        {
            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return 0;
            }

            return ToInt(value);
        }

        public static float ReadFloat(Dictionary<string, object> row, string key)
        {
            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return 0f;
            }

            return ToFloat(value);
        }

        public static bool ReadBool(Dictionary<string, object> row, string key)
        {
            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return false;
            }

            return ToBool(value);
        }

        public static string ReadString(Dictionary<string, object> row, string key)
        {
            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return string.Empty;
            }

            return ToStringValue(value);
        }

        public static TEnum ReadEnum<TEnum>(Dictionary<string, object> row, string key, Func<string, TEnum> parser)
            where TEnum : struct
        {
            if (parser == null)
            {
                throw new ArgumentNullException(nameof(parser));
            }

            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return default(TEnum);
            }

            return parser(ToStringValue(value));
        }

        public static IReadOnlyList<T> ReadArray<T>(Dictionary<string, object> row, string key, Func<object, T> itemConverter)
        {
            if (itemConverter == null)
            {
                throw new ArgumentNullException(nameof(itemConverter));
            }

            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return Array.Empty<T>();
            }

            if (!(value is List<object> list) || list.Count == 0)
            {
                return Array.Empty<T>();
            }

            T[] result = new T[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                result[i] = itemConverter(list[i]);
            }

            return result;
        }

        public static IReadOnlyDictionary<TKey, TValue> ReadMap<TKey, TValue>(
            Dictionary<string, object> row,
            string key,
            Func<string, TKey> keyParser,
            Func<object, TValue> valueConverter)
        {
            if (keyParser == null)
            {
                throw new ArgumentNullException(nameof(keyParser));
            }

            if (valueConverter == null)
            {
                throw new ArgumentNullException(nameof(valueConverter));
            }

            if (row == null || !row.TryGetValue(key, out object value) || value == null)
            {
                return new Dictionary<TKey, TValue>();
            }

            if (!(value is Dictionary<string, object> dict) || dict.Count == 0)
            {
                return new Dictionary<TKey, TValue>();
            }

            Dictionary<TKey, TValue> result = new Dictionary<TKey, TValue>(dict.Count);
            foreach (KeyValuePair<string, object> kv in dict)
            {
                TKey parsedKey = keyParser(kv.Key);
                TValue parsedVal = valueConverter(kv.Value);
                result[parsedKey] = parsedVal;
            }

            return result;
        }

        public static int ToInt(object value)
        {
            if (value == null)
            {
                return 0;
            }

            if (value is long l)
            {
                return checked((int)l);
            }

            if (value is int i)
            {
                return i;
            }

            if (value is double d)
            {
                return checked((int)Math.Round(d));
            }

            if (value is string s)
            {
                if (string.IsNullOrWhiteSpace(s))
                {
                    return 0;
                }

                if (int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    return parsed;
                }

                if (double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDouble))
                {
                    return checked((int)Math.Round(parsedDouble));
                }
            }

            if (value is bool b)
            {
                return b ? 1 : 0;
            }

            throw new FormatException("Cannot convert JSON value '" + value + "' to int.");
        }

        public static float ToFloat(object value)
        {
            if (value == null)
            {
                return 0f;
            }

            if (value is double d)
            {
                return (float)d;
            }

            if (value is long l)
            {
                return l;
            }

            if (value is float f)
            {
                return f;
            }

            if (value is int i)
            {
                return i;
            }

            if (value is string s)
            {
                if (string.IsNullOrWhiteSpace(s))
                {
                    return 0f;
                }

                return float.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            throw new FormatException("Cannot convert JSON value '" + value + "' to float.");
        }

        public static bool ToBool(object value)
        {
            if (value == null)
            {
                return false;
            }

            if (value is bool b)
            {
                return b;
            }

            if (value is long l)
            {
                return l != 0;
            }

            if (value is double d)
            {
                return Math.Abs(d) > double.Epsilon;
            }

            if (value is string s)
            {
                string trimmed = s.Trim();
                if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) || trimmed == "1" ||
                    trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase) || trimmed == "是")
                {
                    return true;
                }

                if (string.IsNullOrEmpty(trimmed) ||
                    trimmed.Equals("false", StringComparison.OrdinalIgnoreCase) || trimmed == "0" ||
                    trimmed.Equals("no", StringComparison.OrdinalIgnoreCase) || trimmed == "否")
                {
                    return false;
                }
            }

            throw new FormatException("Cannot convert JSON value '" + value + "' to bool.");
        }

        public static string ToStringValue(object value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (value is string s)
            {
                return s;
            }

            if (value is bool b)
            {
                return b ? "true" : "false";
            }

            if (value is long l)
            {
                return l.ToString(CultureInfo.InvariantCulture);
            }

            if (value is double d)
            {
                return d.ToString(CultureInfo.InvariantCulture);
            }

            return value.ToString() ?? string.Empty;
        }

        private sealed class Parser
        {
            private readonly string _json;
            private int _pos;

            public Parser(string json)
            {
                _json = json;
                _pos = 0;
            }

            public bool IsAtEnd => _pos >= _json.Length;

            public void SkipWhitespace()
            {
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _json.Length)
                {
                    throw new FormatException("Unexpected end of JSON.");
                }

                char c = _json[_pos];
                switch (c)
                {
                    case '{':
                        return ParseObject();
                    case '[':
                        return ParseArray();
                    case '"':
                        return ParseString();
                    case 't':
                        ExpectLiteral("true");
                        return true;
                    case 'f':
                        ExpectLiteral("false");
                        return false;
                    case 'n':
                        ExpectLiteral("null");
                        return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                        {
                            return ParseNumber();
                        }

                        throw new FormatException("Unexpected character '" + c + "' at position " + _pos + ".");
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                _pos++; // '{'
                Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (_pos < _json.Length && _json[_pos] == '}')
                {
                    _pos++;
                    return dict;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] != '"')
                    {
                        throw new FormatException("Expected object property string key at position " + _pos + ".");
                    }

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _json.Length || _json[_pos] != ':')
                    {
                        throw new FormatException("Expected ':' after object key at position " + _pos + ".");
                    }

                    _pos++;
                    object value = ParseValue();
                    dict[key] = value;

                    SkipWhitespace();
                    if (_pos >= _json.Length)
                    {
                        throw new FormatException("Unterminated JSON object.");
                    }

                    char sep = _json[_pos++];
                    if (sep == '}')
                    {
                        return dict;
                    }

                    if (sep != ',')
                    {
                        throw new FormatException("Expected ',' or '}' in JSON object at position " + (_pos - 1) + ".");
                    }
                }
            }

            private List<object> ParseArray()
            {
                _pos++; // '['
                List<object> list = new List<object>();
                SkipWhitespace();
                if (_pos < _json.Length && _json[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                while (true)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos >= _json.Length)
                    {
                        throw new FormatException("Unterminated JSON array.");
                    }

                    char sep = _json[_pos++];
                    if (sep == ']')
                    {
                        return list;
                    }

                    if (sep != ',')
                    {
                        throw new FormatException("Expected ',' or ']' in JSON array at position " + (_pos - 1) + ".");
                    }
                }
            }

            private string ParseString()
            {
                _pos++; // opening '"'
                StringBuilder sb = new StringBuilder();
                while (_pos < _json.Length)
                {
                    char c = _json[_pos++];
                    if (c == '"')
                    {
                        return sb.ToString();
                    }

                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }

                    if (_pos >= _json.Length)
                    {
                        throw new FormatException("Unterminated escape sequence in JSON string.");
                    }

                    char esc = _json[_pos++];
                    switch (esc)
                    {
                        case '"':
                            sb.Append('"');
                            break;
                        case '\\':
                            sb.Append('\\');
                            break;
                        case '/':
                            sb.Append('/');
                            break;
                        case 'b':
                            sb.Append('\b');
                            break;
                        case 'f':
                            sb.Append('\f');
                            break;
                        case 'n':
                            sb.Append('\n');
                            break;
                        case 'r':
                            sb.Append('\r');
                            break;
                        case 't':
                            sb.Append('\t');
                            break;
                        case 'u':
                            if (_pos + 4 > _json.Length)
                            {
                                throw new FormatException("Invalid \\u escape at position " + (_pos - 2) + ".");
                            }

                            string hex = _json.Substring(_pos, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort codeUnit))
                            {
                                throw new FormatException("Invalid hex escape '\\u" + hex + "'.");
                            }

                            _pos += 4;
                            sb.Append((char)codeUnit);
                            break;
                        default:
                            throw new FormatException("Invalid JSON escape character '\\" + esc + "'.");
                    }
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                if (_json[_pos] == '-')
                {
                    _pos++;
                }

                while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                {
                    _pos++;
                }

                if (_pos < _json.Length && _json[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _json.Length && (_json[_pos] == 'e' || _json[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _json.Length && (_json[_pos] == '+' || _json[_pos] == '-'))
                    {
                        _pos++;
                    }

                    while (_pos < _json.Length && _json[_pos] >= '0' && _json[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                string raw = _json.Substring(start, _pos - start);
                if (!isFloat && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
                {
                    return longVal;
                }

                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal))
                {
                    return doubleVal;
                }

                throw new FormatException("Invalid JSON number '" + raw + "'.");
            }

            private void ExpectLiteral(string literal)
            {
                if (_pos + literal.Length > _json.Length ||
                    string.Compare(_json, _pos, literal, 0, literal.Length, StringComparison.Ordinal) != 0)
                {
                    throw new FormatException("Expected '" + literal + "' at position " + _pos + ".");
                }

                _pos += literal.Length;
            }
        }
    }
}
