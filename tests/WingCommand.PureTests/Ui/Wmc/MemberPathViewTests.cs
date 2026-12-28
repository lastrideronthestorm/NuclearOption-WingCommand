using System.Collections.Generic;
using Xunit;

namespace WingCommand.PureTests
{
    public class MemberPathViewTests
    {
        private readonly List<RouteLeg> legs = new List<RouteLeg>();
        private readonly List<RouteRing> rings = new List<RouteRing>();

        [Fact]
        public void FormationRejoinDrawsCurvedCaptureWithSingleChevronAndContinuation()
        {
            var m = new MemberPathInput
            {
                Badge = "A2",
                State = MemberPathState.Formation,
                Pos = new Vec3(-2000f, 1000f, 0f),
                Vel = new Vec3(0f, 0f, 180f),
                Speed = 180f,
                HasSlot = true,
                SlotPos = new Vec3(0f, 1000f, 2000f),
                SlotVel = new Vec3(0f, 0f, 180f),
                HasLeader = true,
                LeaderPos = new Vec3(-100f, 1000f, 2050f),
                LeaderVel = new Vec3(0f, 0f, 180f),
                LeaderTurnRate = 0.02f,
                InterceptSeconds = 12f,
            };

            MemberPathTone tone = MemberPathView.Build(in m, legs, rings);
            Assert.Equal(MemberPathTone.Element, tone);
            Assert.Equal(6, legs.Count); // 4 capture + 2 leader continuation
            Assert.Single(legs.FindAll(l => l.Active && !l.NoChevron));
            Assert.Contains("REJOIN", legs[3].Text);
            Assert.Equal(1, legs[3].Number);
            Assert.False(legs[4].Active);
            Assert.True(legs[4].NoChevron);
        }

        [Fact]
        public void FormationStationKeepDrawsProjectedForwardArc()
        {
            var m = new MemberPathInput
            {
                Badge = "A2",
                State = MemberPathState.Formation,
                Pos = new Vec3(50f, 1000f, 50f),
                Vel = new Vec3(0f, 0f, 200f),
                Speed = 200f,
                HasSlot = true,
                SlotPos = new Vec3(0f, 1000f, 0f),
                HasLeader = true,
                LeaderVel = new Vec3(0f, 0f, 200f),
                LeaderTurnRate = 0f,
            };

            Assert.Equal(MemberPathTone.Element, MemberPathView.Build(in m, legs, rings));
            Assert.Equal(4, legs.Count);
            Assert.Equal("A2 · FORM", legs[3].Text);
            Assert.Single(legs.FindAll(l => !l.NoChevron));
        }

        [Fact]
        public void FormationHoldOverheadDrawsHoldRingAndInboundLeg()
        {
            var m = new MemberPathInput
            {
                Badge = "A3",
                State = MemberPathState.Formation,
                Behaviour = BehaviourId.HoldOverhead,
                Pos = new Vec3(10000f, 1000f, 0f),
                Speed = 180f,
                HasLeader = true,
                LeaderPos = new Vec3(0f, 1000f, 0f),
            };

            Assert.Equal(MemberPathTone.Element, MemberPathView.Build(in m, legs, rings));
            Assert.Single(rings);
            Assert.Equal("A3 · HOLD", rings[0].Label);
            Assert.Single(legs);
            Assert.Contains("HOLD", legs[0].Text);
        }

        [Fact]
        public void TaskStateDrawsJoinCurveFarAndOrbitArcOnStation()
        {
            WingTask awacs = WingTask.AwacsOrbit(Waypoint.At(0f, 0f), orbitRadius: 8000f);
            var far = new MemberPathInput
            {
                Badge = "B4",
                State = MemberPathState.Task,
                Pos = new Vec3(12000f, 4000f, 0f),
                Vel = new Vec3(-180f, 0f, 0f),
                Speed = 180f,
                HasSlot = true,
                SlotPos = new Vec3(8000f, 4000f, 0f),
                SlotVel = new Vec3(0f, 0f, 180f),
                HasTask = true,
                Task = awacs,
            };
            Assert.Equal(MemberPathTone.Element, MemberPathView.Build(in far, legs, rings));
            Assert.Equal(4, legs.Count);
            Assert.Contains("AWACS", legs[3].Text);

            legs.Clear();
            var onStation = far;
            onStation.Pos = new Vec3(8050f, 4000f, 0f);
            MemberPathView.Build(in onStation, legs, rings);
            Assert.Equal(4, legs.Count);
            Assert.Equal("B4 · AWACS", legs[3].Text);
        }

        [Fact]
        public void EngagedDrawsTargetVectorAndRingWithAttackTone()
        {
            var m = new MemberPathInput
            {
                Badge = "A2",
                State = MemberPathState.Engaged,
                Pos = Vec3.Zero,
                Speed = 250f,
                HasTarget = true,
                TargetPos = new Vec3(0f, 1000f, 5000f),
                TargetName = "SU-27",
            };
            Assert.Equal(MemberPathTone.Attack, MemberPathView.Build(in m, legs, rings));
            Assert.Single(legs);
            Assert.Contains("ATK SU-27", legs[0].Text);
            Assert.Single(rings);
        }

        [Fact]
        public void RecoveringDrawsApproachAndRunwayOrLandingFinal()
        {
            var m = new MemberPathInput
            {
                Badge = "A2",
                State = MemberPathState.Recovering,
                Pos = new Vec3(0f, 1500f, 15000f),
                Speed = 200f,
                IsRefit = true,
                HasApproach = true,
                ApproachPos = new Vec3(0f, 500f, 5000f),
                FieldPos = Vec3.Zero,
                FieldName = "Larix",
            };
            Assert.Equal(MemberPathTone.Caution, MemberPathView.Build(in m, legs, rings));
            Assert.Equal(2, legs.Count);
            Assert.Contains("REFIT", legs[0].Text);
            Assert.True(legs[0].Active);
            Assert.False(legs[1].Active);
            Assert.Equal("Larix", legs[1].Text);
            Assert.Single(rings);

            legs.Clear();
            rings.Clear();
            m.IsLanding = true;
            MemberPathView.Build(in m, legs, rings);
            Assert.Single(legs);
            Assert.Contains("REFIT LAND", legs[0].Text);
        }

        [Fact]
        public void SettlingDrawsTaggedLegAndZoneRing()
        {
            var m = new MemberPathInput
            {
                Badge = "A4",
                State = MemberPathState.Settling,
                Pos = Vec3.Zero,
                Speed = 60f,
                SettlePos = new Vec3(3000f, 0f, 0f),
                IsRescue = true,
            };
            Assert.Equal(MemberPathTone.Caution, MemberPathView.Build(in m, legs, rings));
            Assert.Single(legs);
            Assert.Contains("SAR", legs[0].Text);
            Assert.Single(rings);
        }

        [Fact]
        public void GroundedDrawsTaxiRunwayClimbOutAndRejoin()
        {
            var m = new MemberPathInput
            {
                Badge = "A3",
                State = MemberPathState.Grounded,
                Pos = new Vec3(0f, 0f, 0f),
                Speed = 180f,
                TaxiPoints = new[] { new Vec3(100f, 0f, 0f), new Vec3(200f, 0f, 0f) },
                TaxiCount = 2,
                HasRunway = true,
                RunwayStart = new Vec3(300f, 0f, 0f),
                RunwayEnd = new Vec3(300f, 0f, 1500f),
                HasSlot = true,
                SlotPos = new Vec3(5000f, 1000f, 8000f),
            };
            Assert.Equal(MemberPathTone.Element, MemberPathView.Build(in m, legs, rings));
            Assert.Contains(legs, l => l.Active && l.Text == "A3 · TAKEOFF");
            Assert.Contains(legs, l => !l.Active && l.Text != null && l.Text.Contains("REJOIN"));
        }

        [Fact]
        public void DefendingDrawsEvadeVectorWithCautionTone()
        {
            var m = new MemberPathInput
            {
                Badge = "A2",
                State = MemberPathState.Defending,
                Pos = Vec3.Zero,
                Vel = new Vec3(200f, 0f, 0f),
                Speed = 200f,
            };
            Assert.Equal(MemberPathTone.Caution, MemberPathView.Build(in m, legs, rings));
            Assert.Single(legs);
            Assert.Equal("A2 · EVADE", legs[0].Text);
        }

        [Fact]
        public void MiniRadarFilterShowsActiveTransitionsAndSkipsCloseSteadyFormation()
        {
            var steadyClose = new MemberPathInput
            {
                State = MemberPathState.Formation,
                Behaviour = BehaviourId.StationKeep,
                Pos = new Vec3(50f, 1000f, 50f),
                HasSlot = true,
                SlotPos = new Vec3(0f, 1000f, 0f),
            };
            Assert.False(MemberPathView.ShowUnselectedOnMiniRadar(in steadyClose));

            var rejoining = steadyClose;
            rejoining.Pos = new Vec3(500f, 1000f, 0f);
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(in rejoining));

            var hold = steadyClose;
            hold.Behaviour = BehaviourId.HoldOverhead;
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(in hold));

            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Task }));
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Engaged }));
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Defending }));
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Recovering }));
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Settling }));
            Assert.True(MemberPathView.ShowUnselectedOnMiniRadar(new MemberPathInput { State = MemberPathState.Grounded }));
        }
    }
}
