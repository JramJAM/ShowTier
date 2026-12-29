// SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
// SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace AnimeOrganizer
{
    // The framework serializer silently merges duplicate keys, converts some strings
    // to dates and rounds extension numbers. Keep the same strict data model on GTK
    // and WPF, including the exact number tokens in otherwise opaque metadata.
    internal sealed class ThemeJson
    {
        internal const int MaxBytes = 16 * 1024 * 1024;
        internal static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string text;
        private int position;
        private static readonly Regex Numeric = new Regex(@"\G-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

        internal sealed class Number
        {
            internal readonly string Raw;
            internal Number(string raw) { Raw = raw; }

            // Compare the significant digits before converting to a display value.
            // A tiny negative or a fraction just above one must not round into range.
            internal double Opacity(out bool isDefault)
            {
                isDefault = false;
                string[] parts = Raw.Split('e', 'E');
                string digits = parts[0].Replace(".", "").TrimStart('-', '0');
                if (digits.Length == 0) return 0;
                int point = parts[0].IndexOf('.');
                int decimals = point < 0 ? 0 : parts[0].Length - point - 1;
                int exponent = 0;
                if (parts.Length > 1 && !int.TryParse(parts[1], NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out exponent))
                    exponent = parts[1][0] == '-' ? int.MinValue : int.MaxValue;
                long places = (long)digits.Length - decimals + exponent;
                string significant = digits.TrimEnd('0');
                if (Raw[0] == '-' || places > 1 || (places == 1 && significant != "1"))
                    throw new InvalidDataException("Dialog background dimming must be between 0 and 1.");
                isDefault = places == 0 && significant == "48";
                if (places < -324) return 0;
                string normalized = "0." + significant.Substring(0, Math.Min(18, significant.Length)) +
                    "e" + places.ToString(CultureInfo.InvariantCulture);
                return double.Parse(normalized, CultureInfo.InvariantCulture);
            }
        }

        private ThemeJson(string json)
        {
            text = json;
            if (json.Length > 0 && json[0] == '\uFEFF') position++;
        }

        internal static Dictionary<string, object> Parse(string json)
        {
            if (Utf8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("Choose a JSON file up to 16 MiB.");
            var reader = new ThemeJson(json);
            var root = reader.Value(0) as Dictionary<string, object>;
            reader.Space();
            if (reader.position != json.Length || root == null) throw Invalid();
            return root;
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("Expected valid JSON with unique property names.");
        }

        private void Space()
        {
            while (position < text.Length && " \t\n\r".IndexOf(text[position]) >= 0) position++;
        }

        private bool Take(char token)
        {
            if (position >= text.Length || text[position] != token) return false;
            position++;
            return true;
        }

        private object Value(int depth)
        {
            Space();
            if (position == text.Length) throw Invalid();
            if (depth >= 64 && (text[position] == '{' || text[position] == '[')) throw Invalid();
            if (Take('{'))
            {
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                Space();
                if (Take('}')) return map;
                do
                {
                    Space();
                    string key = Quoted();
                    Space();
                    if (!Take(':') || map.ContainsKey(key)) throw Invalid();
                    map.Add(key, Value(depth + 1));
                    Space();
                } while (Take(','));
                if (!Take('}')) throw Invalid();
                return map;
            }
            if (Take('['))
            {
                var array = new List<object>();
                Space();
                if (Take(']')) return array.ToArray();
                do
                {
                    array.Add(Value(depth + 1));
                    Space();
                } while (Take(','));
                if (!Take(']')) throw Invalid();
                return array.ToArray();
            }
            if (text[position] == '"') return Quoted();
            if (Literal("true")) return true;
            if (Literal("false")) return false;
            if (Literal("null")) return null;
            var match = Numeric.Match(text, position);
            if (!match.Success) throw Invalid();
            position += match.Length;
            return new Number(match.Value);
        }

        private bool Literal(string value)
        {
            if (string.CompareOrdinal(text, position, value, 0, value.Length) != 0) return false;
            position += value.Length;
            return true;
        }

        private string Quoted()
        {
            if (!Take('"')) throw Invalid();
            var result = new StringBuilder();
            while (position < text.Length)
            {
                char c = text[position++];
                if (c == '"')
                {
                    string value = result.ToString();
                    Utf8.GetByteCount(value); // Also check escaped surrogate pairs.
                    return value;
                }
                if (c < ' ') throw Invalid();
                if (c == '\\')
                {
                    if (position == text.Length) throw Invalid();
                    char escape = text[position++];
                    if (escape == 'u')
                    {
                        ushort code;
                        if (position + 4 > text.Length || !ushort.TryParse(text.Substring(position, 4),
                            NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) throw Invalid();
                        position += 4;
                        c = (char)code;
                    }
                    else
                    {
                        int index = "\"\\/bfnrt".IndexOf(escape);
                        if (index < 0) throw Invalid();
                        c = "\"\\/\b\f\n\r\t"[index];
                    }
                }
                result.Append(c);
            }
            throw Invalid();
        }

        internal static byte[] Serialize(Dictionary<string, object> document)
        {
            var output = new StringBuilder();
            Append(output, document);
            if (output.Length > MaxBytes || Utf8.GetByteCount(output.ToString()) > MaxBytes)
                throw new InvalidDataException("The collection exceeds 16 MiB.");
            return Utf8.GetBytes(output.ToString());
        }

        private static void Append(StringBuilder output, object value)
        {
            if (value == null) output.Append("null");
            else if (value is bool) output.Append((bool)value ? "true" : "false");
            else if (value is Number) output.Append(((Number)value).Raw);
            else if (value is string)
            {
                output.Append('"');
                foreach (char c in (string)value)
                {
                    if (c < ' ') output.Append("\\u").Append(((int)c).ToString("x4"));
                    else
                    {
                        if (c == '"' || c == '\\') output.Append('\\');
                        output.Append(c);
                    }
                }
                output.Append('"');
            }
            else if (value is object[])
            {
                output.Append('[');
                bool first = true;
                foreach (object item in (object[])value)
                {
                    if (!first) output.Append(',');
                    Append(output, item);
                    first = false;
                }
                output.Append(']');
            }
            else
            {
                output.Append('{');
                bool first = true;
                foreach (var pair in (Dictionary<string, object>)value)
                {
                    if (!first) output.Append(',');
                    Append(output, pair.Key);
                    output.Append(": ");
                    Append(output, pair.Value);
                    first = false;
                }
                output.Append('}');
            }
        }
    }
}
