using System;
using System.Globalization;
using System.Text;

namespace WingCommand
{
    /// <summary>Engine-free squadron/wing callsign normalizer and formatter (e.g. "Moon" → "MOON SQUADRON", "MOON 2", "MOON 3").
    /// Empty squadron names fall back to the mod's default WNG / WING / A2 labels.</summary>
    internal static class SquadronIdentity
    {
        public const int MaxLength = 14;

        private static readonly string[] Suffixes =
        {
            " SQUADRON", " SQDN", " SQN", " WING", " FLIGHT", " FLT",
        };

        /// <summary>Strips control chars, trims, collapses consecutive spaces, uppercases invariant, and truncates to <see cref="MaxLength"/>.</summary>
        public static string Sanitize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var sb = new StringBuilder(raw.Length);
            bool lastSpace = true;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (char.IsWhiteSpace(ch))
                {
                    if (!lastSpace)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }
                    continue;
                }
                if (char.IsControl(ch)) continue;
                sb.Append(char.ToUpperInvariant(ch));
                lastSpace = false;
            }
            string cleaned = sb.ToString().Trim();
            if (cleaned.Length > MaxLength) cleaned = cleaned.Substring(0, MaxLength).TrimEnd();
            return cleaned;
        }

        /// <summary>Extracts the short flight prefix ("Moon" or "Moon Squadron" → "MOON"); empty when unnamed.</summary>
        public static string FlightCallsign(string squadronName)
        {
            string s = Sanitize(squadronName);
            if (s.Length == 0) return string.Empty;
            for (int i = 0; i < Suffixes.Length; i++)
            {
                string suf = Suffixes[i];
                if (s.Length > suf.Length && s.EndsWith(suf, StringComparison.Ordinal))
                    return s.Substring(0, s.Length - suf.Length).TrimEnd();
            }
            return s;
        }

        /// <summary>First letter or digit of <see cref="FlightCallsign"/> (e.g. "Moon" → 'M'), or '\0' when unnamed.</summary>
        public static char BadgePrefix(string squadronName)
        {
            string callsign = FlightCallsign(squadronName);
            for (int i = 0; i < callsign.Length; i++)
                if (char.IsLetterOrDigit(callsign[i])) return callsign[i];
            return '\0';
        }

        /// <summary>Compact map/HUD/card badge (e.g. "M2" when named "Moon", or "A2"/"B4" when unnamed).</summary>
        public static string Badge(string squadronName, int element, int number)
        {
            if (element < 0 || element >= ElementRoster.MaxElements || number < 0) return null;
            char prefix = BadgePrefix(squadronName);
            string lead = prefix != '\0' ? prefix.ToString() : ElementRoster.Letter(element);
            return lead + number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"MOON 2", "MOON 3", etc., or null when unnamed or <paramref name="number"/> &lt; 1.</summary>
        public static string MemberDesignation(string squadronName, int number)
        {
            if (number < 1) return null;
            string callsign = FlightCallsign(squadronName);
            if (callsign.Length == 0) return null;
            return callsign + " " + number.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>"MOON SQUADRON" (keeping explicit suffixes like "ALPHA WING"), or null when unnamed.</summary>
        public static string SquadronTitle(string squadronName)
        {
            string s = Sanitize(squadronName);
            if (s.Length == 0) return null;
            for (int i = 0; i < Suffixes.Length; i++)
            {
                string suf = Suffixes[i];
                if (s.Length >= suf.Length && s.EndsWith(suf, StringComparison.Ordinal))
                    return s;
            }
            return s + " SQUADRON";
        }

        /// <summary>Short HUD header tag (max 6 chars, e.g. "MOON" or "IRON"); "WNG" when unnamed.</summary>
        public static string HudTag(string squadronName)
        {
            string callsign = FlightCallsign(squadronName);
            if (callsign.Length == 0) return "WNG";
            if (callsign.Length <= 6) return callsign;
            int space = callsign.IndexOf(' ');
            if (space > 0 && space <= 6) return callsign.Substring(0, space);
            return callsign.Substring(0, 6);
        }

        /// <summary>Radio sender label: "MOON 2 (VIPER)" / "MOON 2" when named, else pilot callsign / "#2".</summary>
        public static string RadioSpeaker(string squadronName, int number, string pilotCallsign)
        {
            string pilot = !string.IsNullOrWhiteSpace(pilotCallsign) ? pilotCallsign.Trim() : null;
            string desig = MemberDesignation(squadronName, number);
            if (desig != null)
            {
                if (pilot != null && !string.Equals(pilot, desig, StringComparison.OrdinalIgnoreCase))
                    return desig + " (" + pilot + ")";
                return desig;
            }
            return pilot ?? "#" + number.ToString(CultureInfo.InvariantCulture);
        }
    }
}
