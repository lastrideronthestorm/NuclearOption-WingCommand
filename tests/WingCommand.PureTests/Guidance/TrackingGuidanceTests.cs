using System;
using Xunit;

namespace WingCommand.PureTests
{
    public class TrackingGuidanceTests
    {
        private static readonly AirframeProfile Fighter = new AirframeProfile();

        private static FlightIntent Intent(Vec3 refPos, Vec3 refVel, bool afterburner = false, float spacing = 0f) =>
            new FlightIntent
            {
                Ref = new RefState(refPos, refVel, Vec3.Zero),
                Limits = new SpeedLimits(Fighter.MinimumSpeed(1f), Fighter.MaxSpeed, afterburner, true),
                Precision = 1f,
                Spacing = spacing,
            };

        private static AircraftState At(Vec3 pos, Vec3 vel) =>
            new AircraftState
            {
                Pos = pos, Vel = vel, Tas = vel.Length, Qbar = Isa.DynamicPressure(pos.Y, vel.Length), Fwd = vel.Normalized,
            };

        [Fact]
        public void FarBehindSaturatesAtCatchUpSpeedWithoutAfterburner()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, 10000f), new Vec3(0f, 0f, 200f)),
                At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f)), Fighter);
            Assert.Equal(250f, cmd.VelCmd.Z, 1);   // MilSpeed 255 − 200 − 5
        }

        [Fact]
        public void AfterburnerRaisesCatchUpToTheCap()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, 10000f), new Vec3(0f, 0f, 200f), afterburner: true),
                At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f)), Fighter);
            float expected = Math.Min(Fighter.MaxSpeed - TrackingGuidance.CatchUpMargin, 200f + TrackingGuidance.CatchUpCap);
            Assert.Equal(expected, cmd.VelCmd.Z, 1);
        }

        [Fact]
        public void SlowingLeaderFarAwayDoesNotBrakeDistantWingman()
        {
            var fastFighter = new AirframeProfile { MaxSpeed = 400f, MilSpeed = 340f, ThrustAccelMax = 12f };
            var intent = new FlightIntent
            {
                Ref = new RefState(new Vec3(0f, 2000f, 3000f), new Vec3(0f, 0f, 130f), new Vec3(0f, 0f, -8f)),
                Limits = new SpeedLimits(fastFighter.MinimumSpeed(1f), fastFighter.MaxSpeed, true, true),
                Precision = 1f,
                Spacing = 80f,
            };
            var cmd = TrackingGuidance.Evaluate(intent, At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 260f)), fastFighter);
            Assert.True(cmd.VelCmd.Z >= 320f, $"expected sprint VelCmd.Z >= 320, got {cmd.VelCmd.Z:0.0}");
            Assert.True(cmd.Accel.Z > 2f, $"expected acceleration > 2 m/s², got {cmd.Accel.Z:0.0}");
        }

        [Fact]
        public void LeaderAccelerationFeedforwardAppliesNearSlot()
        {
            var nearIntent = Intent(new Vec3(0f, 2000f, 5f), new Vec3(0f, 0f, 200f));
            nearIntent.Ref = new RefState(nearIntent.Ref.Pos, nearIntent.Ref.Vel, new Vec3(3f, 0f, -3f));
            var zeroNearIntent = Intent(new Vec3(0f, 2000f, 5f), new Vec3(0f, 0f, 200f));
            AircraftState s = At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f));
            GuidanceCommand nearWithAcc = TrackingGuidance.Evaluate(nearIntent, s, Fighter);
            GuidanceCommand nearNoAcc = TrackingGuidance.Evaluate(zeroNearIntent, s, Fighter);
            Assert.Equal(3f, nearWithAcc.Accel.X - nearNoAcc.Accel.X, 3);
            Assert.Equal(-3f, nearWithAcc.Accel.Z - nearNoAcc.Accel.Z, 3);

            var farIntent = Intent(new Vec3(0f, 2000f, TrackingGuidance.FeedforwardFarM + 100f), new Vec3(0f, 0f, 200f));
            farIntent.Ref = new RefState(farIntent.Ref.Pos, farIntent.Ref.Vel, new Vec3(3f, 0f, -3f));
            var zeroFarIntent = Intent(new Vec3(0f, 2000f, TrackingGuidance.FeedforwardFarM + 100f), new Vec3(0f, 0f, 200f));
            AircraftState farState = At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 250f));
            GuidanceCommand farWithAcc = TrackingGuidance.Evaluate(farIntent, farState, Fighter);
            GuidanceCommand farNoAcc = TrackingGuidance.Evaluate(zeroFarIntent, farState, Fighter);
            Assert.Equal(0f, farWithAcc.Accel.X - farNoAcc.Accel.X, 3);
            Assert.Equal(0f, farWithAcc.Accel.Z - farNoAcc.Accel.Z, 3);
        }

        [Fact]
        public void NearTheReferenceOvertakeIsCapped()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, 200f), new Vec3(0f, 0f, 200f), true, spacing: 80f),
                At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f)), Fighter);
            Assert.True(cmd.VelCmd.Z - 200f <= TrackingGuidance.NearOvertakeCap + 1e-3f);
        }

        [Fact]
        public void OnTheReferenceWithMatchedVelocityCommandsItsAcceleration()
        {
            var intent = Intent(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f));
            intent.Ref = new RefState(intent.Ref.Pos, intent.Ref.Vel, new Vec3(3f, 0f, 0f));
            var cmd = TrackingGuidance.Evaluate(intent, At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f)), Fighter);
            Assert.Equal(3f, cmd.Accel.X, 4);
            Assert.Equal(0f, cmd.Accel.Z, 4);
        }

        [Fact]
        public void CrossTrackCorrectionNeverExceedsFortyFiveDegrees()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(50000f, 2000f, 0f), new Vec3(0f, 0f, 200f)),
                At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f)), Fighter);
            float angle = (float)(Math.Atan2(cmd.VelCmd.X, cmd.VelCmd.Z) * 180.0 / Math.PI);
            Assert.InRange(angle, 0f, 45.01f);
        }

        [Fact]
        public void AheadOfTheReferenceSlowsButNeverBelowTheMinimum()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, -3000f), new Vec3(0f, 0f, 120f)),
                At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 120f)), Fighter);
            Assert.True(cmd.VelCmd.Z < 120f);
            Assert.True(cmd.VelCmd.Length >= Fighter.MinimumSpeed(1f) - 1e-3f);
        }

        [Fact]
        public void AheadLowMemberKeepsClimbSpeedFloor()
        {
            float minClimb = TrackingGuidance.ClimbSpeedFactor * Fighter.MinimumSpeed(1f);

            // Ahead of leader and 500 m below: slows below leader's 160 m/s, but retains 1.5 * Vmin(1g) to climb.
            var lowAhead = TrackingGuidance.Evaluate(
                Intent(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 160f)),
                At(new Vec3(0f, 1500f, 1500f), new Vec3(0f, 0f, 120f)), Fighter);
            Assert.True(lowAhead.VelCmd.Length >= minClimb - 1f, $"low-ahead VelCmd speed {lowAhead.VelCmd.Length:0.0} < {minClimb:0.0}");
            Assert.True(lowAhead.VelCmd.Length < 160f, $"expected slowdown below 160 m/s, got {lowAhead.VelCmd.Length:0.0}");

            // Level member ahead of leader is NOT inflated above Vmin(1g).
            var levelAhead = TrackingGuidance.Evaluate(
                Intent(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 160f)),
                At(new Vec3(0f, 2000f, 1500f), new Vec3(0f, 0f, 120f)), Fighter);
            Assert.True(levelAhead.VelCmd.Length < minClimb - 1f, $"level-ahead VelCmd speed {levelAhead.VelCmd.Length:0.0} unexpectedly inflated >= {minClimb:0.0}");
        }

        [Fact]
        public void StoppingLawArrivesWithoutOvershoot()
        {
            // 1D: relative position closed by an aircraft whose speed follows the command with τ_v and
            // whose acceleration is bounded by the braking/thrust capability.
            float gap = 3000f, relVel = 0f, minGap = gap, dt = 1f / 60f;
            for (int i = 0; i < 60 * 180; i++)
            {
                var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, gap), new Vec3(0f, 0f, 200f), true),
                    At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f + relVel)), Fighter);
                float accel = Scalar.Clamp(cmd.Accel.Z, -Fighter.AirbrakeDecel, Fighter.ThrustAccelMax);
                relVel += accel * dt;
                gap -= relVel * dt;
                minGap = Math.Min(minGap, gap);
            }
            Assert.True(minGap > -5f, $"overshot by {-minGap:0.0} m");
            Assert.InRange(gap, -2f, 2f);
        }

        [Fact]
        public void ZeroReferenceVelocityGivesFiniteCommand()
        {
            var cmd = TrackingGuidance.Evaluate(Intent(new Vec3(0f, 2000f, 0f), Vec3.Zero),
                At(new Vec3(0f, 2000f, 0f), Vec3.Zero), Fighter);
            Assert.True(Scalar.IsFinite(cmd.Accel.X) && Scalar.IsFinite(cmd.Accel.Y) && Scalar.IsFinite(cmd.Accel.Z));
        }

        [Fact]
        public void TurnAroundHoldsTheCommandedSpeedInsteadOfBraking()
        {
            // The reference is behind at 200 m/s and the aircraft flies 200 m/s the other way: turn hard, keep speed.
            FlightIntent intent = Intent(new Vec3(0f, 2000f, -3000f), new Vec3(0f, 0f, -200f));
            AircraftState northbound = At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f));
            GuidanceCommand cmd = TrackingGuidance.Evaluate(intent, northbound, Fighter);
            Assert.True(cmd.Accel.Z > -1f, $"brakes at {cmd.Accel.Z:0.0} m/s² while turning around");
            Assert.True(Math.Abs(cmd.Accel.X) > 20f, $"turns at only {cmd.Accel.X:0.0} m/s²");
        }

        [Fact]
        public void LargeTurnsGainSpeedWithoutAJumpAtNinetyDegrees()
        {
            // Northbound at 200 m/s with the command at 280 m/s, 60° to 120° off: turn and speed up (no airbrake),
            // and nothing jumps as the angle passes 90°.
            AircraftState northbound = At(new Vec3(0f, 2000f, 0f), new Vec3(0f, 0f, 200f));
            float Along(float angleDeg) => TrackingGuidance.Evaluate(
                Intent(new Vec3(0f, 2000f, 0f), Vec3.FromHeading(angleDeg, 280f), afterburner: true), northbound, Fighter).Accel.Z;
            foreach (float angle in new[] { 60f, 75f, 85f, 89f, 91f, 95f, 120f })
                Assert.True(Along(angle) > -0.5f, $"brakes at {Along(angle):0.0} m/s² with the command {angle}° off");
            Assert.True(Math.Abs(Along(89f) - Along(91f)) < 1f, $"{Along(89f):0.0} vs {Along(91f):0.0} m/s²");
        }
    }
}
