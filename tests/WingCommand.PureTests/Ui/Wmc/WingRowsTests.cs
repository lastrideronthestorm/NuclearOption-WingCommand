using Xunit;

namespace WingCommand.PureTests
{
    public class WingRowsTests
    {
        private static SnapshotMember M(int slot, MemberDuty duty, BehaviourId b = BehaviourId.StationKeep, float fuel = 1f,
            float ammo = 1f, bool behind = false, bool bingo = false, bool joker = false, bool winchester = false) =>
            SnapshotBuilder.Member((uint)(100 + slot), slot, (byte)b, duty, fuel, ammo, behind, bingo, joker, winchester);

        [Theory]
        [InlineData((int)MemberDuty.Engaged, "FIGHT")]
        [InlineData((int)MemberDuty.Recovering, "RTB")]
        [InlineData((int)MemberDuty.Defending, "DEFEND")]
        [InlineData((int)MemberDuty.Grounded, "GROUND")]
        [InlineData((int)MemberDuty.Settled, "LANDED")]
        [InlineData((int)MemberDuty.Awacs, "AWACS")]
        [InlineData((int)MemberDuty.Formation, "SLOT")]
        public void StateWordFollowsTheDuty(int duty, string word) => Assert.Equal(word, WingRows.State(M(0, (MemberDuty)duty)));

        [Fact]
        public void AwacsStateUsesInfoRail() => Assert.Equal("info", WmcStyle.Rail("AWACS"));

        [Fact]
        public void InFormationTheStateIsTheHudPhase()
        {
            Assert.Equal("JOIN", WingRows.State(M(0, MemberDuty.Formation, BehaviourId.Rejoin)));
            Assert.Equal("BEHIND", WingRows.State(M(0, MemberDuty.Formation, BehaviourId.Rejoin, behind: true)));
            Assert.Equal("HOLD", WingRows.State(M(0, MemberDuty.Formation, BehaviourId.HoldOverhead)));
        }

        [Fact]
        public void FlagsPutFuelBeforeAmmoAndBingoOverJoker()
        {
            Assert.Equal("", WingRows.Flags(M(0, MemberDuty.Formation).Flags));
            Assert.Equal("JOKER", WingRows.Flags(M(0, MemberDuty.Formation, joker: true).Flags));
            Assert.Equal("BINGO", WingRows.Flags(M(0, MemberDuty.Formation, bingo: true, joker: true).Flags));
            Assert.Equal("WINCHESTER", WingRows.Flags(M(0, MemberDuty.Formation, winchester: true).Flags));
            Assert.Equal("BINGO WINCHESTER", WingRows.Flags(M(0, MemberDuty.Formation, bingo: true, winchester: true).Flags));
        }

        [Fact]
        public void NumberCountsFromTwoAsTheHud()
        {
            Assert.Equal("#2", WingRows.Number(0));
            Assert.Equal("#8", WingRows.Number(6));
        }

        [Fact]
        public void SummaryTakesTheLowestFuelAndAmmo()
        {
            var rows = new[] { M(0, MemberDuty.Formation, fuel: 1f, ammo: 0.5f), M(1, MemberDuty.Formation, fuel: 0.2f, ammo: 1f) };
            WingSummary s = WingRows.Summary(rows, 2);
            Assert.Equal(2, s.Count);
            Assert.Equal(0.2f, s.MinFuel, 2);
            Assert.Equal(0.5f, s.MinAmmo, 2);
            Assert.False(s.Bingo);
            rows[1] = M(1, MemberDuty.Formation, fuel: 0.1f, bingo: true);
            Assert.True(WingRows.Summary(rows, 2).Bingo);
        }

        [Fact]
        public void SummaryOfNobodyIsUnknown()
        {
            WingSummary s = WingRows.Summary(new SnapshotMember[8], 0);
            Assert.Equal(0, s.Count);
            Assert.True(float.IsNaN(s.MinFuel));
            Assert.True(float.IsNaN(s.MinAmmo));
        }

        [Fact]
        public void BarIsZeroForUnknownAndClamped()
        {
            // Review M7b-1 I1: an empty wing's NaN summary must not reach a fill's geometry.
            Assert.Equal(0f, WingRows.Bar(float.NaN));
            Assert.Equal(1f, WingRows.Bar(1.5f));
            Assert.Equal(0f, WingRows.Bar(-1f));
            Assert.Equal(0.4f, WingRows.Bar(0.4f), 3);
        }

        [Fact]
        public void IndexOfFollowsTheAircraftWhenSlotsRenumber()
        {
            // Review M7b-1 I2: the selection is an aircraft, not a slot.
            var rows = new[] { M(0, MemberDuty.Formation), M(1, MemberDuty.Formation), M(2, MemberDuty.Formation) };
            uint third = rows[2].Id;
            Assert.Equal(2, WingRows.IndexOf(rows, 3, third));
            rows[0] = rows[2];
            rows[0].Slot = 0;   // #2 died: the old #4 now flies slot 0
            Assert.Equal(0, WingRows.IndexOf(rows, 1, third));
            Assert.Equal(-1, WingRows.IndexOf(rows, 1, rows[1].Id + 99u));
            Assert.Equal(-1, WingRows.IndexOf(rows, 3, 0u));
        }

        [Fact]
        public void TextHelpersUseInvariantUnitsAndADashForUnknown()
        {
            Assert.Equal("1:05", WmcText.Clock(65.4f));
            Assert.Equal("62:00", WmcText.Clock(3720f));
            Assert.Equal("0:00", WmcText.Clock(-3f));
            Assert.Equal("12.4 km", WmcText.Km(12440f));
            Assert.Equal("38%", WmcText.Percent(0.384f));
            Assert.Equal("—", WmcText.Percent(float.NaN));
            Assert.Equal("—", WmcText.Clock(float.NaN));
        }

        [Fact]
        public void PairLabelShowsPlayerWingAndSecondPairUnnamedAndNamed()
        {
            var rows = new[]
            {
                M(0, MemberDuty.Formation),
                M(1, MemberDuty.Formation),
                M(2, MemberDuty.Formation),
            };
            int[] elements = { 0, 1, 1 };

            Assert.Equal("PAIR 1 · YOUR WING", WingRows.PairLabel(rows, 3, 0, elements, ""));
            Assert.Equal("PAIR 2 · LEAD (A4)", WingRows.PairLabel(rows, 3, 1, elements, ""));
            Assert.Equal("PAIR 2 · WING (A3)", WingRows.PairLabel(rows, 3, 2, elements, ""));

            Assert.Equal("MOON 2 · YOUR WING", WingRows.PairLabel(rows, 3, 0, elements, "Moon"));
            Assert.Equal("MOON 3 · LEAD (M4)", WingRows.PairLabel(rows, 3, 1, elements, "Moon"));
            Assert.Equal("MOON 4 · WING (M3)", WingRows.PairLabel(rows, 3, 2, elements, "Moon"));

            Assert.Equal("YOUR WING", WingRows.PairRoleShort(rows, 3, 0, elements, ""));
            Assert.Equal("LEAD (A4)", WingRows.PairRoleShort(rows, 3, 1, elements, ""));
            Assert.Equal("WING (A3)", WingRows.PairRoleShort(rows, 3, 2, elements, ""));
        }

        [Fact]
        public void PairLabelHandlesThreeShipSoloAndNullShapeFallback()
        {
            var rows = new[]
            {
                M(0, MemberDuty.Formation),
                M(1, MemberDuty.Formation),
            };
            int[] elements = { 0, 1, 1 };

            Assert.Equal("PAIR 1 · YOUR WING", WingRows.PairLabel(rows, 2, 0, elements, ""));
            Assert.Equal("PAIR 2 · SOLO", WingRows.PairLabel(rows, 2, 1, elements, ""));
            Assert.Equal("SOLO", WingRows.PairRoleShort(rows, 2, 1, elements, ""));

            var fourShip = new[]
            {
                M(0, MemberDuty.Formation),
                M(1, MemberDuty.Formation),
                M(2, MemberDuty.Formation),
            };
            Assert.Equal("PAIR 1 · YOUR WING", WingRows.PairLabel(fourShip, 3, 0, null, ""));
            Assert.Equal("PAIR 2 · LEAD (A4)", WingRows.PairLabel(fourShip, 3, 1, null, ""));
            Assert.Equal("PAIR 2 · WING (A3)", WingRows.PairLabel(fourShip, 3, 2, null, ""));
        }

        [Fact]
        public void PairLabelHandlesDetachedElementPairsAndSolo()
        {
            SnapshotMember b3 = M(1, MemberDuty.Formation);
            b3.Element = 1;
            SnapshotMember b4 = M(2, MemberDuty.Formation);
            b4.Element = 1;
            var pair = new[] { b3, b4 };

            Assert.Equal("ELEM B · LEAD (B4)", WingRows.PairLabel(pair, 2, 0, null, ""));
            Assert.Equal("ELEM B · WING (B3)", WingRows.PairLabel(pair, 2, 1, null, ""));
            Assert.Equal("LEAD (B4)", WingRows.PairRoleShort(pair, 2, 0, null, ""));
            Assert.Equal("WING (B3)", WingRows.PairRoleShort(pair, 2, 1, null, ""));

            Assert.Equal("ELEM B · SOLO", WingRows.PairLabel(pair, 1, 0, null, ""));
            Assert.Equal("SOLO", WingRows.PairRoleShort(pair, 1, 0, null, ""));
        }
    }
}
