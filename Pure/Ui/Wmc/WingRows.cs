using System.Globalization;

namespace WingCommand
{
    /// <summary>The SQUADRON tab's words for a member, from its snapshot entry (spec M7b §3): the host and a client read the
    /// same entry.</summary>
    internal static class WingRows
    {
        /// <summary>"#2" for slot 0 (the leader is #1), as the HUD numbers members.</summary>
        public static string Number(int slot) => "#" + (slot + 2).ToString(CultureInfo.InvariantCulture);

        /// <summary>FIGHT, RTB, DEFEND, GROUND or LANDED by duty; in formation the HUD phase (JOIN, SLOT, HOLD, TRAIL,
        /// BEHIND).</summary>
        public static string State(in SnapshotMember m)
        {
            switch ((MemberDuty)m.Duty)
            {
                case MemberDuty.Engaged: return "FIGHT";
                case MemberDuty.Recovering: return "RTB";
                case MemberDuty.Defending: return "DEFEND";
                case MemberDuty.Grounded: return "GROUND";
                case MemberDuty.Settled: return "LANDED";
                case MemberDuty.Awacs: return "AWACS";
                default:
                    return WingHudText.Phase((BehaviourId)m.Behaviour, (m.Flags & (byte)SnapshotFlags.FallingBehind) != 0);
            }
        }

        /// <summary>BINGO over JOKER, then WINCHESTER; empty when none.</summary>
        public static string Flags(byte flags)
        {
            var f = (SnapshotFlags)flags;
            string fuel = (f & SnapshotFlags.Bingo) != 0 ? "BINGO" : (f & SnapshotFlags.Joker) != 0 ? "JOKER" : "";
            string ammo = (f & SnapshotFlags.Winchester) != 0 ? "WINCHESTER" : "";
            return fuel.Length == 0 ? ammo : ammo.Length == 0 ? fuel : fuel + " " + ammo;
        }

        public static float Fraction(byte b) => b / 255f;

        /// <summary>A fill fraction: NaN (nobody) → 0, clamped to 0–1 (review M7b-1 I1).</summary>
        public static float Bar(float fraction) => float.IsNaN(fraction) ? 0f : fraction < 0f ? 0f : fraction > 1f ? 1f : fraction;

        /// <summary>The row of the aircraft with persistent id <paramref name="id"/>, or -1 (0 is no aircraft). Slots
        /// renumber when a member leaves; the id does not (review M7b-1 I2).</summary>
        public static int IndexOf(SnapshotMember[] rows, int count, uint id)
        {
            if (id == 0u) return -1;
            for (int i = 0; i < count; i++)
                if (rows[i].Id == id) return i;
            return -1;
        }

        /// <summary>Compact pair-role label for a member row (e.g. "PAIR 1 · YOUR WING", "PAIR 2 · LEAD (A4)",
        /// "PAIR 2 · WING (A3)", or with a squadron name "MOON 2 · YOUR WING", "MOON 3 · LEAD (M4)").
        /// <paramref name="shapeElements"/> is the active formation's <see cref="FormationDefinition.Element"/> map (null falls
        /// back to standard 2-ship pairs).</summary>
        public static string PairLabel(SnapshotMember[] rows, int count, int rowIndex, int[] shapeElements, string squadronName)
        {
            ResolvePair(rows, count, rowIndex, shapeElements, squadronName, out string prefix, out string role);
            return prefix.Length == 0 ? role : prefix + " · " + role;
        }

        /// <summary>Short partner-only role word (e.g. "YOUR WING", "LEAD (A4)", "WING (A3)", or "SOLO").</summary>
        public static string PairRoleShort(SnapshotMember[] rows, int count, int rowIndex, int[] shapeElements, string squadronName)
        {
            ResolvePair(rows, count, rowIndex, shapeElements, squadronName, out _, out string role);
            return role;
        }

        private static void ResolvePair(SnapshotMember[] rows, int count, int rowIndex, int[] shapeElements, string squadronName,
            out string prefix, out string role)
        {
            prefix = "";
            role = "";
            if (rows == null || rowIndex < 0 || rowIndex >= count || count > rows.Length) return;

            SnapshotMember m = rows[rowIndex];
            int el = m.Element;
            var elemIdx = new int[count];
            int elCount = 0;
            for (int i = 0; i < count; i++)
                if (rows[i].Element == el) elemIdx[elCount++] = i;

            for (int i = 1; i < elCount; i++)
            {
                int k = elemIdx[i];
                byte slot = rows[k].Slot;
                int j = i - 1;
                while (j >= 0 && rows[elemIdx[j]].Slot > slot)
                {
                    elemIdx[j + 1] = elemIdx[j];
                    j--;
                }
                elemIdx[j + 1] = k;
            }

            int slotInElement = -1;
            for (int k = 0; k < elCount; k++)
                if (elemIdx[k] == rowIndex)
                {
                    slotInElement = k;
                    break;
                }
            if (slotInElement < 0) return;

            string BadgeOf(int k)
            {
                SnapshotMember r = rows[elemIdx[k]];
                return SquadronIdentity.Badge(squadronName, r.Element, r.Slot + 2)
                    ?? (ElementRoster.Letter(r.Element) + (r.Slot + 2).ToString(CultureInfo.InvariantCulture));
            }

            string desig = SquadronIdentity.MemberDesignation(squadronName, m.Slot + 2);
            if (el == 0)
            {
                int GroupOf(int k) => shapeElements != null && k < shapeElements.Length ? shapeElements[k] : (k + 1) / 2;
                int g = GroupOf(slotInElement);
                if (g == 0)
                {
                    prefix = desig ?? "PAIR 1";
                    role = "YOUR WING";
                    return;
                }
                int leadK = -1, wingK = -1;
                for (int k = 0; k < elCount; k++)
                {
                    if (GroupOf(k) != g) continue;
                    if (leadK < 0) leadK = k;
                    else if (wingK < 0) wingK = k;
                }
                prefix = desig ?? ("PAIR " + (g + 1).ToString(CultureInfo.InvariantCulture));
                if (slotInElement == leadK) role = wingK >= 0 ? "LEAD (" + BadgeOf(wingK) + ")" : "SOLO";
                else role = "WING (" + BadgeOf(leadK) + ")";
                return;
            }

            int pair = slotInElement / 2;
            int pLead = pair * 2;
            int pWing = pLead + 1 < elCount ? pLead + 1 : -1;
            prefix = desig ?? ("ELEM " + ElementRoster.Letter(el));
            if (slotInElement == pLead) role = pWing >= 0 ? "LEAD (" + BadgeOf(pWing) + ")" : "SOLO";
            else role = "WING (" + BadgeOf(pLead) + ")";
        }

        /// <summary>The metric row: the lowest fuel and ammo (NaN for nobody) and whether anyone is at bingo.</summary>
        public static WingSummary Summary(SnapshotMember[] rows, int count)
        {
            var s = new WingSummary { Count = count, MinFuel = float.NaN, MinAmmo = float.NaN };
            for (int i = 0; i < count; i++)
            {
                float fuel = Fraction(rows[i].Fuel), ammo = Fraction(rows[i].Ammo);
                if (float.IsNaN(s.MinFuel) || fuel < s.MinFuel) s.MinFuel = fuel;
                if (float.IsNaN(s.MinAmmo) || ammo < s.MinAmmo) s.MinAmmo = ammo;
                if ((rows[i].Flags & (byte)SnapshotFlags.Bingo) != 0) s.Bingo = true;
            }
            return s;
        }
    }

    internal struct WingSummary
    {
        public int Count;
        public float MinFuel, MinAmmo;
        public bool Bingo;
    }
}
