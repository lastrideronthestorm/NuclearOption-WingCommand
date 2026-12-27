using System.Globalization;
using Xunit;

namespace WingCommand.PureTests
{
    public class WingHudTextTests
    {
        [Theory]
        [InlineData((int)BehaviourId.Rejoin, false, "JOIN")]
        [InlineData((int)BehaviourId.StationKeep, false, "SLOT")]
        [InlineData((int)BehaviourId.HoldOverhead, false, "HOLD")]
        [InlineData((int)BehaviourId.Trail, false, "TRAIL")]
        [InlineData((int)BehaviourId.Rejoin, true, "BEHIND")]
        [InlineData((int)BehaviourId.Defend, true, "DEFEND")]   // review M5c minor: evading outranks falling behind
        [InlineData((int)BehaviourId.React, true, "MNVR")]   // a maneuver outranks falling behind too
        public void PhaseCodes(int behaviour, bool behind, string expected) =>
            Assert.Equal(expected, WingHudText.Phase((BehaviourId)behaviour, behind));

        [Fact]
        public void BindingShowsTheMostUrgentLimit()
        {
            Assert.Equal("", WingHudText.Binding(default));
            Assert.Equal("BANK TERR", WingHudText.Binding(new BindingReport { BankBy = ConstraintId.Terrain }));
            Assert.Equal("NZ ENV", WingHudText.Binding(new BindingReport { NzBy = ConstraintId.Envelope }));
            Assert.Equal("VERT TERR", WingHudText.Binding(new BindingReport { VerticalBy = ConstraintId.Terrain }));
            Assert.Equal("COLL", WingHudText.Binding(new BindingReport { CollisionActive = true, BankBy = ConstraintId.Authority }));
            Assert.Equal("GCAS", WingHudText.Binding(new BindingReport { GcasActive = true, CollisionActive = true }));
        }

        [Fact]
        public void MemberRowNumbersWingmenFromTwo() =>
            Assert.Equal("2  SLOT     12m  BANK TERR", WingHudText.Member(0, "SLOT", 12.4f, "BANK TERR"));

        [Fact]
        public void MemberRowWithoutBindingHasNoTrailingSpace() =>
            Assert.Equal("4  JOIN   1850m", WingHudText.Member(2, "JOIN", 1849.6f, ""));

        [Fact]
        public void AutopilotAnnunciatorListsModesAndTargets()
        {
            var h = new HoldSpec
            {
                Lateral = LateralHold.Heading, HeadingDeg = 270.4f, Vertical = VerticalHold.Altitude, AltitudeM = 3200.2f,
                Speed = true, SpeedMps = 220f,
            };
            Assert.Equal("AP HDG 270  ALT 3200  SPD 792", WingHudText.Autopilot(h, false, false));
            Assert.Equal("AP (HDG 270)  ALT 3200  SPD 792", WingHudText.Autopilot(h, true, false));
        }

        [Fact]
        public void HeadingWrapsToThreeDigits()
        {
            var h = new HoldSpec { Lateral = LateralHold.Heading, HeadingDeg = -0.2f };
            Assert.Equal("AP HDG 000", WingHudText.Autopilot(h, false, false));
            h.HeadingDeg = 359.7f;
            Assert.Equal("AP HDG 000", WingHudText.Autopilot(h, false, false));
        }

        [Fact]
        public void AnnunciatorIsInvariantUnderAPolishLocale()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
                var h = new HoldSpec { Lateral = LateralHold.Level, Vertical = VerticalHold.VerticalSpeed, VerticalSpeedMps = 2.5f };
                Assert.Equal("AP LVL  VS +2.5", WingHudText.Autopilot(h, false, false));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void NothingEngagedShowsNothing() => Assert.Equal("", WingHudText.Autopilot(default, false, false));

        [Fact]
        public void SettlePhasesShowLandDownLift()
        {
            Assert.Equal("LAND", WingHudText.Settle(SettlePhase.Approach));
            Assert.Equal("LAND", WingHudText.Settle(SettlePhase.Descend));
            Assert.Equal("DOWN", WingHudText.Settle(SettlePhase.Down));
            Assert.Equal("LIFT", WingHudText.Settle(SettlePhase.LiftOff));
            Assert.Null(WingHudText.Settle(SettlePhase.Done));
        }

        [Fact]
        public void DutyShowsFightRecoveryAndAwacs()
        {
            Assert.Equal("FIGHT", WingHudText.Duty(true, false, RecoveryIntent.Rtb));
            Assert.Equal("FIGHT", WingHudText.Duty(true, false, RecoveryIntent.Rtb, awacs: true));
            Assert.Equal("RTB", WingHudText.Duty(false, true, RecoveryIntent.Rtb));
            Assert.Equal("RTB", WingHudText.Duty(false, true, RecoveryIntent.Rtb, awacs: true));
            Assert.Equal("REFIT", WingHudText.Duty(false, true, RecoveryIntent.Refit));
            Assert.Equal("AWACS", WingHudText.Duty(false, false, RecoveryIntent.Rtb, awacs: true));
            Assert.Null(WingHudText.Duty(false, false, RecoveryIntent.Rtb));
        }

        [Fact]
        public void BingoTimeShowsUnderTenMinutes()
        {
            Assert.Equal("B 4:05", WingHudText.BingoTime(245f));
            Assert.Equal("", WingHudText.BingoTime(600f));
            Assert.Equal("", WingHudText.BingoTime(float.PositiveInfinity));
            Assert.Equal("B 0:00", WingHudText.BingoTime(-3f));
            Assert.Equal("2  FIGHT   812m  B 4:05", WingHudText.Member(0, "FIGHT", 812f, "", "B 4:05"));
        }

        [Theory]
        [InlineData("finger-four-right", "Finger Four (strong right)", "F4-R")]
        [InlineData("echelon-left", "Echelon Left", "ECH-L")]
        [InlineData("combat-spread", "Combat Spread", "SPRD")]
        [InlineData("diamond", "Diamond", "DIAMOND")]
        [InlineData("custom-id", "Long Custom Name (left)", "LONG CU")]
        public void ShortFormationAbbreviatesBuiltInsAndCustomNames(string id, string name, string expected) =>
            Assert.Equal(expected, WingHudText.ShortFormation(id, name));

        [Theory]
        [InlineData("Close", "CLS")]
        [InlineData("Standard", "STD")]
        [InlineData("Open", "OPN")]
        [InlineData("Spread", "SPR")]
        public void ShortSpacingUsesCompactCodes(string spacing, string expected) =>
            Assert.Equal(expected, WingHudText.ShortSpacing(spacing));

        [Fact]
        public void HudHeaderIsCompactAndHandlesAutopilot()
        {
            Assert.Equal("WNG [F4-R STD]", WingHudText.HudHeader("finger-four-right", "Finger Four (strong right)", "Standard", 2));
            Assert.Equal("WNG [ECH-R CLS]", WingHudText.HudHeader("echelon-right", "Echelon Right", "Close", 1));
            Assert.Equal("AUTOPILOT", WingHudText.HudHeader("wedge", "Wedge", "Standard", 0));
            Assert.Equal("AUTOPILOT", WingHudText.HudHeader(null, null, "Standard", 2));
        }

        [Fact]
        public void GlyphForMapsSemanticStates()
        {
            Assert.Equal(WingHudText.HudGlyph.Locked, WingHudText.GlyphFor("SLOT", false));
            Assert.Equal(WingHudText.HudGlyph.Locked, WingHudText.GlyphFor("DOWN", false));
            Assert.Equal(WingHudText.HudGlyph.Locked, WingHudText.GlyphFor("AWACS", false));
            Assert.Equal(WingHudText.HudGlyph.Transit, WingHudText.GlyphFor("JOIN", false));
            Assert.Equal(WingHudText.HudGlyph.Transit, WingHudText.GlyphFor("HOLD", false));
            Assert.Equal(WingHudText.HudGlyph.Combat, WingHudText.GlyphFor("FIGHT", false));
            Assert.Equal(WingHudText.HudGlyph.Return, WingHudText.GlyphFor("RTB", false));
            Assert.Equal(WingHudText.HudGlyph.Return, WingHudText.GlyphFor("REFIT", false));
            Assert.Equal(WingHudText.HudGlyph.Alert, WingHudText.GlyphFor("DEFEND", false));
            Assert.Equal(WingHudText.HudGlyph.Alert, WingHudText.GlyphFor("BEHIND", false));
            Assert.Equal(WingHudText.HudGlyph.Alert, WingHudText.GlyphFor("SLOT", true));
        }

        [Fact]
        public void CalmAlphaHoldsFullThenFadesToFloor()
        {
            Assert.Equal(1f, WingHudText.CalmAlpha(true, false, false, 10f));
            Assert.Equal(1f, WingHudText.CalmAlpha(false, true, false, 10f));
            Assert.Equal(1f, WingHudText.CalmAlpha(false, false, true, 10f));
            Assert.Equal(1f, WingHudText.CalmAlpha(false, false, false, 4f));
            Assert.Equal(0.81f, WingHudText.CalmAlpha(false, false, false, 5f), 2);
            Assert.Equal(WingHudText.CalmMinAlpha, WingHudText.CalmAlpha(false, false, false, 6f), 3);
            Assert.Equal(WingHudText.CalmMinAlpha, WingHudText.CalmAlpha(false, false, false, 30f), 3);
        }

        [Fact]
        public void FormatDistanceCompactTrimsPaddingInvariantly()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
                Assert.Equal("12m", WingHudText.FormatDistanceCompact(12.4f));
                Assert.Equal("850m", WingHudText.FormatDistanceCompact(850f));
                Assert.Equal("1.8k", WingHudText.FormatDistanceCompact(1840f));
                Assert.Equal("12.4k", WingHudText.FormatDistanceCompact(12400f));
                Assert.Equal("0m", WingHudText.FormatDistanceCompact(-5f));
                Assert.Equal("0m", WingHudText.FormatDistanceCompact(float.NaN));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void CriticalAlertShowsUrgentLimitsAndBingoOnly()
        {
            Assert.Equal("GCAS", WingHudText.CriticalAlert(new BindingReport { GcasActive = true, CollisionActive = true }, "B 4:05"));
            Assert.Equal("COLL", WingHudText.CriticalAlert(new BindingReport { CollisionActive = true }, "B 4:05"));
            Assert.Equal("B 4:05", WingHudText.CriticalAlert(new BindingReport { BankBy = ConstraintId.Terrain }, "B 4:05"));
            Assert.Equal("", WingHudText.CriticalAlert(new BindingReport { BankBy = ConstraintId.Terrain }, ""));
            Assert.Equal("", WingHudText.CriticalAlert(new BindingReport { NzBy = ConstraintId.Envelope }, ""));
            Assert.Equal("", WingHudText.CriticalAlert(new BindingReport { VerticalBy = ConstraintId.Terrain }, ""));
            Assert.Equal("", WingHudText.CriticalAlert(new BindingReport { SpeedBy = ConstraintId.Envelope }, ""));
        }

        [Fact]
        public void FormatDistanceUsesMetresAndCompactKilometresInvariantly()
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
                Assert.Equal("  12m", WingHudText.FormatDistance(12.4f));
                Assert.Equal(" 850m", WingHudText.FormatDistance(850f));
                Assert.Equal(" 1.8k", WingHudText.FormatDistance(1840f));
                Assert.Equal("12.4k", WingHudText.FormatDistance(12400f));
                Assert.Equal("   0m", WingHudText.FormatDistance(-15f));
                Assert.Equal("   0m", WingHudText.FormatDistance(float.NaN));
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }

        [Fact]
        public void HudMemberFormatsCompactAsciiRows()
        {
            string slot = WingHudText.HudMember("A2", "SLOT", 12f, "");
            Assert.Equal("A2 SLOT    12m", slot);
            Assert.All(slot, ch => Assert.True(ch < 128));

            string fight = WingHudText.HudMember("A3", "FIGHT", 1840f, "");
            Assert.Equal("A3 FIGHT  1.8k", fight);
            Assert.All(fight, ch => Assert.True(ch < 128));

            string alert = WingHudText.HudMember("B4", "RTB", 4200f, "GCAS");
            Assert.Equal("B4 RTB    4.2k GCAS", alert);
            Assert.All(alert, ch => Assert.True(ch < 128));
        }
    }
}
