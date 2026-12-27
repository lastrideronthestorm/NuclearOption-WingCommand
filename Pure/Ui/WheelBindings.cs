using System;
using System.Globalization;
using System.Text;

namespace WingCommand
{
    /// <summary>Persistent backup of the player's 5-command wheel bindings under <c>config/WingCommand/v1/wheel.user.json</c>
    /// so bindings survive schema resets, config rewrites, or restarts.</summary>
    internal struct WheelBindings
    {
        public string Stick;
        /// <summary>Serialized <c>KeyboardShortcut</c>; null means unset in file, empty string means explicitly unbound.</summary>
        public string Key;
        public bool HasStickInput;
        public WheelStickInput StickInput;
        public bool HasHoldToOpen;
        public bool HoldToOpen;

        public static string ToJson(in WheelBindings b)
        {
            var sb = new StringBuilder(128);
            sb.Append("{\n");
            bool wrote = false;
            if (b.Stick != null)
            {
                sb.Append("  \"stick\": ");
                AppendJsonString(sb, b.Stick);
                wrote = true;
            }
            if (b.Key != null)
            {
                if (wrote) sb.Append(",\n");
                sb.Append("  \"key\": ");
                AppendJsonString(sb, b.Key);
                wrote = true;
            }
            if (b.HasStickInput)
            {
                if (wrote) sb.Append(",\n");
                sb.Append("  \"stickInput\": ");
                AppendJsonString(sb, b.StickInput.ToString());
                wrote = true;
            }
            if (b.HasHoldToOpen)
            {
                if (wrote) sb.Append(",\n");
                sb.Append("  \"holdToOpen\": ").Append(b.HoldToOpen ? "true" : "false");
                wrote = true;
            }
            if (wrote) sb.Append('\n');
            sb.Append('}');
            return sb.ToString();
        }

        public static bool TryParse(string json, out WheelBindings result)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(json)) return false;
            int pos = 0;
            SkipWs(json, ref pos);
            if (pos >= json.Length || json[pos] != '{') return false;
            pos++;
            SkipWs(json, ref pos);
            if (pos < json.Length && json[pos] == '}')
            {
                pos++;
                SkipWs(json, ref pos);
                return pos == json.Length;
            }

            while (pos < json.Length)
            {
                SkipWs(json, ref pos);
                if (!TryReadString(json, ref pos, out string name)) return false;
                SkipWs(json, ref pos);
                if (pos >= json.Length || json[pos] != ':') return false;
                pos++;
                SkipWs(json, ref pos);

                if (string.Equals(name, "stick", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull(json, ref pos)) result.Stick = null;
                    else if (TryReadString(json, ref pos, out string s)) result.Stick = s;
                    else return false;
                }
                else if (string.Equals(name, "key", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull(json, ref pos)) result.Key = null;
                    else if (TryReadString(json, ref pos, out string k)) result.Key = k;
                    else return false;
                }
                else if (string.Equals(name, "stickInput", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeNull(json, ref pos)) result.HasStickInput = false;
                    else if (TryReadString(json, ref pos, out string si) && Enum.TryParse(si, true, out WheelStickInput parsed))
                    {
                        result.HasStickInput = true;
                        result.StickInput = parsed;
                    }
                    else if (!SkipUnknownValue(json, ref pos)) return false;
                }
                else if (string.Equals(name, "holdToOpen", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryConsumeLiteral(json, ref pos, "true")) { result.HasHoldToOpen = true; result.HoldToOpen = true; }
                    else if (TryConsumeLiteral(json, ref pos, "false")) { result.HasHoldToOpen = true; result.HoldToOpen = false; }
                    else if (TryConsumeNull(json, ref pos)) result.HasHoldToOpen = false;
                    else return false;
                }
                else
                {
                    if (!SkipUnknownValue(json, ref pos)) return false;
                }

                SkipWs(json, ref pos);
                if (pos >= json.Length) return false;
                if (json[pos] == ',') { pos++; continue; }
                if (json[pos] == '}')
                {
                    pos++;
                    SkipWs(json, ref pos);
                    return pos == json.Length;
                }
                return false;
            }
            return false;
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(ch);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void SkipWs(string s, ref int pos)
        {
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
        }

        private static bool TryConsumeNull(string s, ref int pos) => TryConsumeLiteral(s, ref pos, "null");

        private static bool TryConsumeLiteral(string s, ref int pos, string literal)
        {
            if (pos + literal.Length > s.Length) return false;
            if (string.Compare(s, pos, literal, 0, literal.Length, StringComparison.Ordinal) != 0) return false;
            int end = pos + literal.Length;
            if (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '_')) return false;
            pos = end;
            return true;
        }

        private static bool TryReadString(string s, ref int pos, out string value)
        {
            value = null;
            if (pos >= s.Length || s[pos] != '"') return false;
            pos++;
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                char ch = s[pos++];
                if (ch == '"')
                {
                    value = sb.ToString();
                    return true;
                }
                if (ch == '\\')
                {
                    if (pos >= s.Length) return false;
                    char esc = s[pos++];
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
                            if (pos + 4 > s.Length) return false;
                            if (!int.TryParse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                return false;
                            sb.Append((char)code);
                            pos += 4;
                            break;
                        default:
                            return false;
                    }
                }
                else
                {
                    if (ch < 0x20) return false;
                    sb.Append(ch);
                }
            }
            return false;
        }

        private static bool SkipUnknownValue(string s, ref int pos)
        {
            if (pos >= s.Length) return false;
            if (s[pos] == '"') return TryReadString(s, ref pos, out _);
            if (TryConsumeLiteral(s, ref pos, "true") || TryConsumeLiteral(s, ref pos, "false") || TryConsumeNull(s, ref pos))
                return true;
            if (s[pos] == '-' || char.IsDigit(s[pos]))
            {
                pos++;
                while (pos < s.Length && (char.IsDigit(s[pos]) || s[pos] == '.' || s[pos] == 'e' || s[pos] == 'E' || s[pos] == '+' || s[pos] == '-'))
                    pos++;
                return true;
            }
            if (s[pos] == '{' || s[pos] == '[')
            {
                int depth = 0;
                while (pos < s.Length)
                {
                    char ch = s[pos];
                    if (ch == '"')
                    {
                        if (!TryReadString(s, ref pos, out _)) return false;
                        continue;
                    }
                    pos++;
                    if (ch == '{' || ch == '[') depth++;
                    else if (ch == '}' || ch == ']')
                    {
                        depth--;
                        if (depth == 0) return true;
                    }
                }
                return false;
            }
            return false;
        }
    }
}
