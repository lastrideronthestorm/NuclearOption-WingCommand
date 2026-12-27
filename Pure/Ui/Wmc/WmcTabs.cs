using System;

namespace WingCommand
{
    /// <summary>The bezel's three top-level tabs: COMMAND (live tactical orders), PLAN (formation, options, mission plan,
    /// route, timeline, log), and WING (supply, loadout, roster, studio, inspect). Each control id's prefix names its tab,
    /// so a press from automation shows the page it lives on.</summary>
    internal static class WmcTabs
    {
        public const int Command = 0, Plan = 1, Wing = 2;

        // Compatibility aliases for callers/scenarios using the older 5-tab names.
        public const int Tactical = Command, Behaviour = Plan, Supply = Wing, Loadout = Wing, Squadron = Wing;

        public static readonly string[] Labels = { "COMMAND", "PLAN", "WING" };

        /// <summary>The first logistics tab index.</summary>
        public const int FirstLogistics = Wing;

        private static readonly string[][] prefixes =
        {
            new[] { "tac." },
            new[] { "form.", "opt.", "plan." },
            new[] { "sup.", "lo.", "wing.", "sq.", "insp." },
        };

        /// <summary>A tab by its label (any case, including legacy names); −1 when there is none. Numbers are refused.</summary>
        public static int Index(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            if (string.Equals(name, "COMMAND", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "TACTICAL", StringComparison.OrdinalIgnoreCase))
                return Command;
            if (string.Equals(name, "PLAN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "BEHAVIOUR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "FORM", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "OPTIONS", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "ROUTE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "TIMELINE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "LOG", StringComparison.OrdinalIgnoreCase))
                return Plan;
            if (string.Equals(name, "WING", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "SUPPLY", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "LOADOUT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "SQUADRON", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "ROSTER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "STUDIO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "INSPECT", StringComparison.OrdinalIgnoreCase))
                return Wing;
            return -1;
        }

        /// <summary>The tab a control id belongs to; −1 for the header's own controls and unknown ids.</summary>
        public static int Of(string id)
        {
            if (id == null) return -1;
            for (int i = 0; i < prefixes.Length; i++)
                foreach (string p in prefixes[i])
                    if (id.StartsWith(p, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>The x of the rule between the flying and the logistics tabs on a <paramref name="width"/> px tab bar.</summary>
        public static float GroupRuleX(float width, int tabs) => tabs > 0 ? width * FirstLogistics / tabs : 0f;
    }
}
