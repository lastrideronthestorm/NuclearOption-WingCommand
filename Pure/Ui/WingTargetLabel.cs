using System;

namespace WingCommand
{
    /// <summary>Formats wingman pilot labels displayed wherever Nuclear Option shows multiplayer player names.</summary>
    internal static class WingTargetLabel
    {
        public static string Format(string badge, string callsign, string name, string squadron = null, int number = 0)
        {
            string pilot = !string.IsNullOrWhiteSpace(callsign) ? callsign.Trim()
                : !string.IsNullOrWhiteSpace(name) ? name.Trim() : null;
            string desig = SquadronIdentity.MemberDesignation(squadron, number);
            if (desig != null)
                return pilot != null ? desig + " · " + pilot : desig;
            string cleanBadge = !string.IsNullOrWhiteSpace(badge) ? badge.Trim() : null;
            if (cleanBadge != null && pilot != null) return cleanBadge + " " + pilot;
            return pilot ?? cleanBadge;
        }

        public static string ReplaceHeader(string currentText, string currentHeader, string wantedHeader)
        {
            string text = currentText ?? string.Empty;
            string suffix = !string.IsNullOrEmpty(currentHeader) &&
                            text.StartsWith(currentHeader, StringComparison.Ordinal)
                ? text.Substring(currentHeader.Length)
                : string.Empty;
            return (wantedHeader ?? string.Empty) + suffix;
        }

        public static string PrependLine(string label, string currentText)
        {
            string text = currentText ?? string.Empty;
            if (string.IsNullOrEmpty(label)) return text;
            string prefix = label + "\n";
            return text.StartsWith(prefix, StringComparison.Ordinal) ? text : prefix + text;
        }
    }
}
