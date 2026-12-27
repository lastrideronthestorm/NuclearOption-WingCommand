using System;
using System.Globalization;
using System.Text;

namespace WingCommand
{
    /// <summary>Text for the wing HUD panel: member phase, slot error and the most urgent binding limit, plus the
    /// autopilot annunciator. Invariant formatting and metric units (m, km/h, m/s). Called by the HUD at ≤ 5 Hz,
    /// never on the flight hot path.</summary>
    internal static class WingHudText
    {
        public static string Phase(BehaviourId behaviour, bool fallingBehind)
        {
            // Evading a missile outranks falling behind (the rejoin planner keeps running under the defence).
            if (fallingBehind && behaviour != BehaviourId.Defend && behaviour != BehaviourId.React) return "BEHIND";
            switch (behaviour)
            {
                case BehaviourId.StationKeep: return "SLOT";
                case BehaviourId.HoldOverhead: return "HOLD";
                case BehaviourId.Trail: return "TRAIL";
                case BehaviourId.Defend: return "DEFEND";
                case BehaviourId.React: return "MNVR";
                default: return "JOIN";
            }
        }

        /// <summary>GCAS, then a collision nudge, then the first axis a constraint bound.</summary>
        public static string Binding(in BindingReport r)
        {
            if (r.GcasActive) return "GCAS";
            if (r.CollisionActive) return "COLL";
            if (r.BankBy != ConstraintId.None) return "BANK " + Short(r.BankBy);
            if (r.NzBy != ConstraintId.None) return "NZ " + Short(r.NzBy);
            if (r.VerticalBy != ConstraintId.None) return "VERT " + Short(r.VerticalBy);
            if (r.SpeedBy != ConstraintId.None) return "SPD " + Short(r.SpeedBy);
            return "";
        }

        public static float BingoShowSeconds = 600f;

        /// <summary>A helicopter landing here: LAND on the way down, DOWN on the ground, LIFT on the way up (spec M4 §5).</summary>
        public static string Settle(SettlePhase phase) =>
            phase == SettlePhase.Approach || phase == SettlePhase.Descend ? "LAND"
            : phase == SettlePhase.Down ? "DOWN"
            : phase == SettlePhase.LiftOff ? "LIFT"
            : null;

        /// <summary>FIGHT while engaged, RTB/REFIT while recovering (spec M5 §6.2), AWACS on station, else null (the formation phase).</summary>
        public static string Duty(bool engaged, bool recovering, RecoveryIntent intent, bool awacs = false) =>
            engaged ? "FIGHT" : recovering ? (intent == RecoveryIntent.Refit ? "REFIT" : "RTB") : awacs ? "AWACS" : null;

        /// <summary>"B m:ss" to bingo under <see cref="BingoShowSeconds"/>, else empty.</summary>
        public static string BingoTime(float seconds)
        {
            if (!(seconds < BingoShowSeconds)) return "";
            int s = Math.Max(0, (int)seconds);
            return string.Format(CultureInfo.InvariantCulture, "B {0}:{1:00}", s / 60, s % 60);
        }

        public static string Member(int slot, string phase, float slotErrorM, string binding, string bingo) =>
            Member(slot, phase, slotErrorM, string.IsNullOrEmpty(bingo) ? binding : string.IsNullOrEmpty(binding) ? bingo : bingo + " " + binding);

        public static string Member(int slot, string phase, float slotErrorM, string binding) =>
            string.Format(CultureInfo.InvariantCulture, "{0}  {1,-6}{2,5:0}m  {3}", slot + 2, phase, slotErrorM, binding)
                .TrimEnd();

        public static string ShortFormation(string shapeId, string shapeName)
        {
            string key = (shapeId ?? "").Trim().ToLowerInvariant();
            string nameKey = (shapeName ?? "").Trim().ToLowerInvariant();
            string code = FormationCode(key) ?? FormationCode(nameKey);
            if (code != null) return code;

            string raw = !string.IsNullOrWhiteSpace(shapeName) ? shapeName : shapeId ?? "";
            int paren = raw.IndexOf('(');
            if (paren >= 0) raw = raw.Substring(0, paren);
            raw = raw.Trim().ToUpperInvariant();
            return raw.Length > 7 ? raw.Substring(0, 7) : raw;
        }

        private static string FormationCode(string key)
        {
            switch (key)
            {
                case "finger-four-right":
                case "finger four (strong right)": return "F4-R";
                case "finger-four-left":
                case "finger four (strong left)": return "F4-L";
                case "echelon-right":
                case "echelon right": return "ECH-R";
                case "echelon-left":
                case "echelon left": return "ECH-L";
                case "echelon-staggered":
                case "echelon (staggered)": return "ECH-S";
                case "line-abreast":
                case "line abreast": return "LINE";
                case "combat-spread":
                case "combat spread": return "SPRD";
                case "fluid-four":
                case "fluid four": return "FL4";
                case "offset-box":
                case "offset box": return "OBOX";
                case "staggered-trail":
                case "staggered trail": return "STRL";
                case "heavy-stream":
                case "heavy stream": return "STRM";
                case "high-cover":
                case "high cover": return "HICOV";
                case "low-cover":
                case "low cover": return "LOCOV";
                case "sweep-ahead":
                case "sweep ahead": return "SWEEP";
                case "close-escort":
                case "close escort": return "ESCRT";
                default: return null;
            }
        }

        public static string ShortSpacing(string spacingName)
        {
            if (string.IsNullOrWhiteSpace(spacingName)) return "";
            string key = spacingName.Trim();
            if (string.Equals(key, "Close", StringComparison.OrdinalIgnoreCase)) return "CLS";
            if (string.Equals(key, "Standard", StringComparison.OrdinalIgnoreCase)) return "STD";
            if (string.Equals(key, "Open", StringComparison.OrdinalIgnoreCase)) return "OPN";
            if (string.Equals(key, "Spread", StringComparison.OrdinalIgnoreCase)) return "SPR";
            string upper = key.ToUpperInvariant();
            return upper.Length > 4 ? upper.Substring(0, 4) : upper;
        }

        /// <summary>Critical alerts only for the compact HUD: GCAS, collision nudge, or low-fuel bingo time.</summary>
        public static string CriticalAlert(in BindingReport r, string bingo)
        {
            if (r.GcasActive) return "GCAS";
            if (r.CollisionActive) return "COLL";
            return !string.IsNullOrEmpty(bingo) ? bingo : "";
        }

        public enum HudGlyph : byte
        {
            Locked = 0,
            Transit = 1,
            Combat = 2,
            Alert = 3,
            Return = 4,
        }

        public static float CalmHoldSeconds = 4f, CalmFadeSeconds = 2f, CalmMinAlpha = 0.62f;

        public static HudGlyph GlyphFor(string phase, bool isAlert)
        {
            if (isAlert || phase == "DEFEND" || phase == "BEHIND") return HudGlyph.Alert;
            if (phase == "FIGHT") return HudGlyph.Combat;
            if (phase == "RTB" || phase == "REFIT") return HudGlyph.Return;
            if (phase == "SLOT" || phase == "DOWN" || phase == "AWACS") return HudGlyph.Locked;
            return HudGlyph.Transit;
        }

        public static float CalmAlpha(bool anyNonSlot, bool anyAlert, bool autopilotActive, float secondsSinceChange)
        {
            if (anyNonSlot || anyAlert || autopilotActive || secondsSinceChange <= CalmHoldSeconds) return 1f;
            float t = (secondsSinceChange - CalmHoldSeconds) / CalmFadeSeconds;
            if (t >= 1f) return CalmMinAlpha;
            return 1f - (1f - CalmMinAlpha) * t;
        }

        public static string HudHeader(string shapeId, string shapeName, string spacingName, int memberCount, string squadron = null)
        {
            if (memberCount <= 0 || (string.IsNullOrEmpty(shapeId) && string.IsNullOrEmpty(shapeName))) return "AUTOPILOT";
            var sb = new StringBuilder();
            sb.Append(SquadronIdentity.HudTag(squadron)).Append(" [").Append(ShortFormation(shapeId, shapeName));
            string sp = ShortSpacing(spacingName);
            if (sp.Length > 0) sb.Append(' ').Append(sp);
            sb.Append(']');
            return sb.ToString();
        }

        public static string FormatDistance(float metres)
        {
            if (float.IsNaN(metres) || metres < 0f) metres = 0f;
            return metres < 1000f
                ? string.Format(CultureInfo.InvariantCulture, "{0,4:0}m", metres)
                : string.Format(CultureInfo.InvariantCulture, "{0,4:0.0}k", metres / 1000f);
        }

        public static string FormatDistanceCompact(float metres)
        {
            if (float.IsNaN(metres) || metres < 0f) metres = 0f;
            return metres < 1000f
                ? string.Format(CultureInfo.InvariantCulture, "{0:0}m", metres)
                : string.Format(CultureInfo.InvariantCulture, "{0:0.0}k", metres / 1000f);
        }

        public static string HudMember(string badge, string phase, float slotErrorM, string criticalAlert)
        {
            string b = badge ?? "";
            string p = phase ?? "";
            string dist = FormatDistance(slotErrorM);
            return string.IsNullOrEmpty(criticalAlert)
                ? string.Format(CultureInfo.InvariantCulture, "{0,-2} {1,-5} {2}", b, p, dist).TrimEnd()
                : string.Format(CultureInfo.InvariantCulture, "{0,-2} {1,-5} {2} {3}", b, p, dist, criticalAlert).TrimEnd();
        }

        public static string Autopilot(in HoldSpec h, bool lateralOverride, bool verticalOverride) =>
            Autopilot(h, lateralOverride, verticalOverride, -1, 0);

        /// <summary>The annunciator; NAV names the leg flown (<paramref name="navIndex"/> of <paramref name="navCount"/>, 0-based)
        /// when it is known.</summary>
        public static string Autopilot(in HoldSpec h, bool lateralOverride, bool verticalOverride, int navIndex, int navCount)
        {
            var sb = new StringBuilder();
            if (h.Lateral == LateralHold.Level) Part(sb, "LVL", lateralOverride);
            else if (h.Lateral == LateralHold.Nav)
                Part(sb, navCount > 0 && navIndex >= 0
                    ? "NAV " + (navIndex + 1).ToString(CultureInfo.InvariantCulture) + "/" + navCount.ToString(CultureInfo.InvariantCulture)
                    : "NAV", lateralOverride);
            else if (h.Lateral == LateralHold.Heading)
            {
                int hdg = (int)Math.Round(h.HeadingDeg) % 360;
                if (hdg < 0) hdg += 360;
                Part(sb, "HDG " + hdg.ToString("000", CultureInfo.InvariantCulture), lateralOverride);
            }
            if (h.Vertical == VerticalHold.Altitude)
                Part(sb, "ALT " + h.AltitudeM.ToString("0", CultureInfo.InvariantCulture), verticalOverride);
            else if (h.Vertical == VerticalHold.VerticalSpeed)
                Part(sb, "VS " + h.VerticalSpeedMps.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture), verticalOverride);
            if (h.Speed) Part(sb, "SPD " + (h.SpeedMps * 3.6f).ToString("0", CultureInfo.InvariantCulture), false);
            return sb.Length == 0 ? "" : "AP " + sb;
        }

        private static void Part(StringBuilder sb, string text, bool overridden)
        {
            if (sb.Length > 0) sb.Append("  ");
            sb.Append(overridden ? "(" + text + ")" : text);
        }

        private static string Short(ConstraintId id)
        {
            switch (id)
            {
                case ConstraintId.Collision: return "COLL";
                case ConstraintId.Terrain: return "TERR";
                case ConstraintId.Envelope: return "ENV";
                case ConstraintId.Gcas: return "GCAS";
                case ConstraintId.Authority: return "AUTH";
                default: return "";
            }
        }
    }
}
