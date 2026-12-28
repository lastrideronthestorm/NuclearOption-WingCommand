using System;

namespace WingCommand
{
    /// <summary>How a flight stick steers selection while the 5-command wheel is open.</summary>
    internal enum WheelStickInput { Auto, HatOnly, StickAxis }

    /// <summary>The five core wingman orders on the basic radial command wheel.</summary>
    internal enum BasicWingOrder : byte { FormUp = 0, AttackTarget = 1, Engage = 2, OrbitHere = 3, Rtb = 4 }

    internal struct WheelMemberInfo
    {
        public uint Id;
        public int Element;
        public bool IsAwacs;
        public bool InRawScope;
    }

    internal struct WheelScopeResult
    {
        public bool HasTarget;
        public bool AwacsOnly;
        public int Count;
        public WingScope Scope;
    }

    internal readonly struct WheelSlice
    {
        public readonly BasicWingOrder Order;
        public readonly string Label;
        public readonly string ShortLabel;
        public readonly string IconKey;
        public readonly bool Caution;
        public readonly bool RequiresTarget;

        public WheelSlice(BasicWingOrder order, string label, string iconKey, bool caution, bool requiresTarget)
            : this(order, label, label, iconKey, caution, requiresTarget) { }

        public WheelSlice(BasicWingOrder order, string label, string shortLabel, string iconKey, bool caution, bool requiresTarget)
        {
            Order = order;
            Label = label;
            ShortLabel = shortLabel;
            IconKey = iconKey;
            Caution = caution;
            RequiresTarget = requiresTarget;
        }
    }

    /// <summary>Engine-free data and input math for the vanilla-styled 5-command wingman radial wheel.</summary>
    internal static class CommandWheelModel
    {
        public const int SliceCount = 5;
        public const float DefaultStickDeadzone = 0.35f;
        public const float MouseArmPixels = 12f;
        public const float MouseDeltaThreshold = 0.05f;
        public const float MouseDeltaGain = 16f;

        /// <summary>Fixed 5-slice clockwise order from 12 o'clock (0°, 72°, 144°, 216°, 288°) for muscle memory.</summary>
        public static readonly WheelSlice[] Slices =
        {
            new WheelSlice(BasicWingOrder.FormUp, "FORM UP", "FORM", "rejoin", caution: false, requiresTarget: false),
            new WheelSlice(BasicWingOrder.AttackTarget, "ATTACK TARGET", "ATTACK", "attack", caution: false, requiresTarget: true),
            new WheelSlice(BasicWingOrder.Engage, "ENGAGE", "ENGAGE", "engage", caution: false, requiresTarget: false),
            new WheelSlice(BasicWingOrder.OrbitHere, "ORBIT HERE", "ORBIT", "orbit", caution: false, requiresTarget: false),
            new WheelSlice(BasicWingOrder.Rtb, "RTB", "RTB", "rtb", caution: true, requiresTarget: false),
        };

        /// <summary>Discrete R/L/U/Down stepping matching vanilla <c>RadialMenuMain.ControlButtons</c>, with diagonal entry
        /// and cross-wheel jumps.</summary>
        public static int StepDirectional(int current, bool right, bool left, bool up, bool down, int count = SliceCount)
        {
            if (count <= 0) return -1;
            if (right && left) { right = false; left = false; }
            if (up && down) { up = false; down = false; }
            if (!right && !left && !up && !down) return current;

            if (current < 0 || current >= count)
            {
                bool horiz = right || left;
                bool vert = up || down;
                if (horiz && vert)
                {
                    float vx = right ? 1f : -1f;
                    float vy = up ? 1f : -1f;
                    return ResolveAnalogSector(vx, vy, -1, 0.1f);
                }
                if (up) return 0;
                if (right) return (int)Math.Round(0.25 * count, MidpointRounding.AwayFromZero) % count;
                if (down) return (int)Math.Floor(0.5 * count) % count;
                return (int)Math.Round(0.75 * count, MidpointRounding.AwayFromZero) % count;
            }

            float angle = current * (360f / count);
            if (angle > 225f && angle < 315f)
            {
                if (up) return Wrap(current + 1, count);
                if (down) return Wrap(current - 1, count);
                if (right) return Wrap((int)Math.Round(0.25 * count, MidpointRounding.AwayFromZero), count);
                return current;
            }
            if (angle > 135f && angle <= 225f)
            {
                if (right) return Wrap(current - 1, count);
                if (left) return Wrap(current + 1, count);
                if (up) return angle < 180f ? Wrap(current - 1, count) : angle > 180f ? Wrap(current + 1, count) : 0;
                return current;
            }
            if (angle > 45f && angle <= 135f)
            {
                if (up) return Wrap(current - 1, count);
                if (down) return Wrap(current + 1, count);
                if (left) return Wrap((int)Math.Round(0.75 * count, MidpointRounding.AwayFromZero), count);
                return current;
            }
            if (right) return Wrap(current + 1, count);
            if (left) return Wrap(current - 1, count);
            if (down) return (int)Math.Floor(0.5 * count) % count;
            return current;
        }

        private static int Wrap(int index, int count) => ((index % count) + count) % count;

        /// <summary>Turns an 8-way POV HAT switch's button states into a normalized X/Y direction vector (+Y = up/12 o'clock).</summary>
        public static bool ResolveHatVector(
            bool up, bool right, bool down, bool left,
            bool upRight, bool downRight, bool downLeft, bool upLeft,
            out float x, out float y)
        {
            x = 0f;
            y = 0f;
            if (up || upRight || upLeft) y += 1f;
            if (down || downRight || downLeft) y -= 1f;
            if (right || upRight || downRight) x += 1f;
            if (left || upLeft || downLeft) x -= 1f;

            float lenSq = x * x + y * y;
            if (lenSq < 0.01f)
            {
                x = 0f;
                y = 0f;
                return false;
            }
            float inv = 1f / (float)Math.Sqrt(lenSq);
            x *= inv;
            y *= inv;
            return true;
        }

        /// <summary>Maps an analog axis or HAT vector (+Y up, +X right) into one of the 5 sectors, or -1 inside the deadzone.</summary>
        public static int ResolveAnalogSector(float axisX, float axisY, int previous, float deadzone = DefaultStickDeadzone)
        {
            float magSq = axisX * axisX + axisY * axisY;
            if (magSq < deadzone * deadzone) return -1;
            float scale = RadialSelection.PointerRadius;
            return RadialSelection.FromPointer(axisX * scale, axisY * scale, previous, SliceCount);
        }

        /// <summary>Pointer selection while the cursor is visible: ignores the stationary cursor position where the wheel
        /// opened until the mouse actually moves <see cref="MouseArmPixels"/>, avoiding accidental slice picks.</summary>
        public static int StepVisibleMouse(float mouseX, float mouseY, float openX, float openY,
            float centerX, float centerY, int current, ref bool mouseArmed, ref bool selectionSticky)
        {
            float mdx = mouseX - openX;
            float mdy = mouseY - openY;
            if (!mouseArmed)
            {
                if (mdx * mdx + mdy * mdy < MouseArmPixels * MouseArmPixels) return current;
                mouseArmed = true;
                selectionSticky = false;
            }
            if (selectionSticky) return current;
            return RadialSelection.FromPointer(mouseX - centerX, mouseY - centerY, current, SliceCount);
        }

        /// <summary>Relative look-delta selection for hidden/locked cockpit flight, matching vanilla <c>RadialMenuMain.ControlAxis</c>.</summary>
        public static int StepCockpitMouseDelta(float deltaX, float deltaY, int current,
            ref float virtualX, ref float virtualY, ref bool mouseArmed, ref bool selectionSticky)
        {
            bool moved = Math.Abs(deltaX) > MouseDeltaThreshold || Math.Abs(deltaY) > MouseDeltaThreshold;
            if (moved)
            {
                mouseArmed = true;
                selectionSticky = false;
                virtualX += deltaX * MouseDeltaGain;
                virtualY += deltaY * MouseDeltaGain;
                float len = (float)Math.Sqrt(virtualX * virtualX + virtualY * virtualY);
                if (len > RadialSelection.PointerRadius)
                {
                    float k = RadialSelection.PointerRadius / len;
                    virtualX *= k;
                    virtualY *= k;
                }
            }
            if (!mouseArmed || selectionSticky) return current;
            return RadialSelection.FromPointer(virtualX, virtualY, current, SliceCount);
        }

        /// <summary>Formats a captured flight stick button as <c>device:button</c> so <see cref="HotasBinding.TryParse"/> round-trips.</summary>
        public static string FormatHotasCapture(string deviceName, int buttonOneBased)
        {
            if (buttonOneBased < 1) buttonOneBased = 1;
            string clean = string.IsNullOrWhiteSpace(deviceName) ? "any" : deviceName.Trim();
            clean = clean.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (clean.Length == 0) clean = "any";
            return clean + ":" + buttonOneBased.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string FormatCenterTitle(int hoveredIndex, string squadron = null) =>
            hoveredIndex >= 0 && hoveredIndex < Slices.Length
                ? Slices[hoveredIndex].Label
                : (SquadronIdentity.SquadronTitle(squadron) ?? "WING COMMAND");

        /// <summary>Resolves the effective command-wheel scope after stripping all active AWACS members. Returns
        /// <c>HasTarget = false</c> when no non-AWACS members are in scope.</summary>
        public static WheelScopeResult ResolveWheelScope(WheelMemberInfo[] members, int count, bool buildScope = true)
        {
            if (members == null || count <= 0) return default;
            int n = Math.Min(count, members.Length);
            int nonAwacsInScope = 0, awacsInScope = 0, totalNonAwacs = 0, totalAwacs = 0;
            int singleElement = -1;
            for (int i = 0; i < n; i++)
            {
                WheelMemberInfo m = members[i];
                if (m.IsAwacs)
                {
                    totalAwacs++;
                    if (m.InRawScope) awacsInScope++;
                    continue;
                }
                totalNonAwacs++;
                if (!m.InRawScope) continue;
                nonAwacsInScope++;
                if (singleElement == -1) singleElement = m.Element;
                else if (singleElement >= 0 && singleElement != m.Element) singleElement = -2;
            }
            if (nonAwacsInScope == 0)
            {
                return new WheelScopeResult
                {
                    HasTarget = false,
                    AwacsOnly = awacsInScope > 0 || totalAwacs > 0,
                    Count = 0,
                    Scope = default,
                };
            }
            if (!buildScope)
            {
                return new WheelScopeResult
                {
                    HasTarget = true,
                    AwacsOnly = false,
                    Count = nonAwacsInScope,
                    Scope = default,
                };
            }
            if (totalAwacs == 0 && nonAwacsInScope == totalNonAwacs)
            {
                return new WheelScopeResult
                {
                    HasTarget = true,
                    AwacsOnly = false,
                    Count = nonAwacsInScope,
                    Scope = WingScope.Wing,
                };
            }
            if (singleElement >= 0)
            {
                int elemTotal = 0;
                for (int i = 0; i < n; i++)
                    if (members[i].Element == singleElement) elemTotal++;
                if (elemTotal == nonAwacsInScope)
                {
                    return new WheelScopeResult
                    {
                        HasTarget = true,
                        AwacsOnly = false,
                        Count = nonAwacsInScope,
                        Scope = WingScope.OfElement(singleElement),
                    };
                }
            }
            var ids = new uint[nonAwacsInScope];
            int k = 0;
            for (int i = 0; i < n; i++)
                if (members[i].InRawScope && !members[i].IsAwacs) ids[k++] = members[i].Id;
            return new WheelScopeResult
            {
                HasTarget = true,
                AwacsOnly = false,
                Count = nonAwacsInScope,
                Scope = WingScope.OfMembers(ids),
            };
        }

        public static string FormatCenterSubtitle(int hoveredIndex, int wingCount, string formationCode, bool hasTarget, string targetName, bool awacsOnly = false)
        {
            if (hoveredIndex >= 0 && hoveredIndex < Slices.Length && Slices[hoveredIndex].RequiresTarget)
                return RadialSelection.FormatTargetSubtitle(hasTarget, targetName, "NO TARGET LOCKED");
            if (wingCount <= 0)
                return awacsOnly ? "AWACS ON STATION · USE WMC" : "NO WINGMEN · OPEN WMC";
            string countText = wingCount == 1 ? "1 WINGMAN" : wingCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " WINGMEN";
            string form = string.IsNullOrWhiteSpace(formationCode) ? "FORM" : formationCode;
            return countText + " · " + form;
        }

        public static string FormatCompactSubtitle(int hoveredIndex, int wingCount, bool hasTarget, string targetName, bool awacsOnly = false)
        {
            if (hoveredIndex >= 0 && hoveredIndex < Slices.Length && Slices[hoveredIndex].RequiresTarget)
                return hasTarget && !string.IsNullOrWhiteSpace(targetName) ? targetName.ToUpperInvariant() : "NO TARGET";
            if (wingCount <= 0) return awacsOnly ? "AWACS ONLY" : "NO WINGMEN";
            return wingCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + " WNG";
        }
    }
}
