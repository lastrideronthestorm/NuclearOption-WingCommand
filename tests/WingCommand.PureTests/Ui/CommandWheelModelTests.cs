using System;
using Xunit;

namespace WingCommand.PureTests
{
    public class CommandWheelModelTests
    {
        [Fact]
        public void WheelDefinesFiveFixedBasicOrders()
        {
            Assert.Equal(5, CommandWheelModel.Slices.Length);
            Assert.Equal(BasicWingOrder.FormUp, CommandWheelModel.Slices[0].Order);
            Assert.Equal(BasicWingOrder.AttackTarget, CommandWheelModel.Slices[1].Order);
            Assert.Equal(BasicWingOrder.Engage, CommandWheelModel.Slices[2].Order);
            Assert.Equal(BasicWingOrder.OrbitHere, CommandWheelModel.Slices[3].Order);
            Assert.Equal(BasicWingOrder.Rtb, CommandWheelModel.Slices[4].Order);
            Assert.True(CommandWheelModel.Slices[1].RequiresTarget);
            Assert.True(CommandWheelModel.Slices[4].Caution);
            foreach (WheelSlice s in CommandWheelModel.Slices)
            {
                Assert.False(string.IsNullOrWhiteSpace(s.Label));
                Assert.False(string.IsNullOrWhiteSpace(s.IconKey));
            }
        }

        [Fact]
        public void FiveSectorGeometryMatchesStickAnglesWithDeadzoneAndHysteresis()
        {
            for (int i = 0; i < 5; i++)
            {
                double rad = i * (2.0 * Math.PI / 5.0);
                Assert.Equal(i, CommandWheelModel.ResolveAnalogSector((float)Math.Sin(rad), (float)Math.Cos(rad), -1));
            }
            Assert.Equal(-1, CommandWheelModel.ResolveAnalogSector(0f, 0f, 2));
            Assert.Equal(-1, CommandWheelModel.ResolveAnalogSector(0.15f, 0.15f, 2));
            // Hysteresis keeps previous sector slightly past exact 36° boundary.
            double b = 38.0 * Math.PI / 180.0;
            Assert.Equal(0, CommandWheelModel.ResolveAnalogSector((float)Math.Sin(b), (float)Math.Cos(b), 0));
        }

        [Fact]
        public void HatVectorResolutionHandlesCardinalDiagonalAndNeutral()
        {
            Assert.False(CommandWheelModel.ResolveHatVector(false, false, false, false, false, false, false, false, out _, out _));

            Assert.True(CommandWheelModel.ResolveHatVector(true, false, false, false, false, false, false, false, out float ux, out float uy));
            Assert.Equal(0f, ux, 3);
            Assert.Equal(1f, uy, 3);
            Assert.Equal(0, CommandWheelModel.ResolveAnalogSector(ux, uy, -1));

            Assert.True(CommandWheelModel.ResolveHatVector(false, false, false, false, false, true, false, false, out float drx, out float dry));
            Assert.True(drx > 0.6f && dry < -0.6f);
            Assert.Equal(2, CommandWheelModel.ResolveAnalogSector(drx, dry, -1));
        }

        [Fact]
        public void HotasCaptureFormatsAndRoundTripsThroughHotasBinding()
        {
            string formatted = CommandWheelModel.FormatHotasCapture("  VKB-Sim Gunfighter  ", 12);
            Assert.Equal("VKB-Sim Gunfighter:12", formatted);
            Assert.True(HotasBinding.TryParse(formatted, out HotasBinding parsed));
            Assert.Equal(12, parsed.Button);
            Assert.True(parsed.Matches("VKB-Sim Gunfighter MKIII"));

            string fallback = CommandWheelModel.FormatHotasCapture("", 0);
            Assert.Equal("any:1", fallback);
            Assert.True(HotasBinding.TryParse(fallback, out HotasBinding fb));
            Assert.Null(fb.Device);
            Assert.Equal(1, fb.Button);
        }

        [Fact]
        public void CenterHubFormatsDynamicTitleAndSubtitle()
        {
            Assert.Equal("WING COMMAND", CommandWheelModel.FormatCenterTitle(-1));
            Assert.Equal("ENGAGE", CommandWheelModel.FormatCenterTitle(2));
            Assert.Equal("3 WINGMEN · FNGR R", CommandWheelModel.FormatCenterSubtitle(0, 3, "FNGR R", false, null));
            Assert.Equal("NO TARGET LOCKED", CommandWheelModel.FormatCenterSubtitle(1, 3, "FNGR R", false, null));
            Assert.Equal("TARGET: T-90M", CommandWheelModel.FormatCenterSubtitle(1, 3, "FNGR R", true, "T-90M"));
            Assert.Equal("NO WINGMEN · OPEN WMC", CommandWheelModel.FormatCenterSubtitle(0, 0, "FNGR R", false, null));
        }

        [Fact]
        public void ShortLabelsArePresentAndCompact()
        {
            foreach (WheelSlice s in CommandWheelModel.Slices)
            {
                Assert.False(string.IsNullOrWhiteSpace(s.ShortLabel));
                Assert.InRange(s.ShortLabel.Length, 1, 8);
            }
        }

        [Fact]
        public void StepDirectionalMatchesVanillaFromNeutralAndAllSlices()
        {
            // From neutral (-1): cardinal and diagonal entry
            Assert.Equal(0, CommandWheelModel.StepDirectional(-1, false, false, true, false));
            Assert.Equal(1, CommandWheelModel.StepDirectional(-1, true, false, false, false));
            Assert.Equal(2, CommandWheelModel.StepDirectional(-1, false, false, false, true));
            Assert.Equal(4, CommandWheelModel.StepDirectional(-1, false, true, false, false));
            Assert.Equal(1, CommandWheelModel.StepDirectional(-1, true, false, true, false));
            Assert.Equal(2, CommandWheelModel.StepDirectional(-1, true, false, false, true));
            Assert.Equal(3, CommandWheelModel.StepDirectional(-1, false, true, false, true));
            Assert.Equal(4, CommandWheelModel.StepDirectional(-1, false, true, true, false));

            // Slice 0 (top, 0°): right->1, left->4, down->2, up->0
            Assert.Equal(1, CommandWheelModel.StepDirectional(0, true, false, false, false));
            Assert.Equal(4, CommandWheelModel.StepDirectional(0, false, true, false, false));
            Assert.Equal(2, CommandWheelModel.StepDirectional(0, false, false, false, true));
            Assert.Equal(0, CommandWheelModel.StepDirectional(0, false, false, true, false));

            // Slice 1 (right, 72°): up->0, down->2, left->4, right->1
            Assert.Equal(0, CommandWheelModel.StepDirectional(1, false, false, true, false));
            Assert.Equal(2, CommandWheelModel.StepDirectional(1, false, false, false, true));
            Assert.Equal(4, CommandWheelModel.StepDirectional(1, false, true, false, false));
            Assert.Equal(1, CommandWheelModel.StepDirectional(1, true, false, false, false));

            // Slice 2 (bottom-right, 144°): right->1, left->3, up->1, down->2
            Assert.Equal(1, CommandWheelModel.StepDirectional(2, true, false, false, false));
            Assert.Equal(3, CommandWheelModel.StepDirectional(2, false, true, false, false));
            Assert.Equal(1, CommandWheelModel.StepDirectional(2, false, false, true, false));
            Assert.Equal(2, CommandWheelModel.StepDirectional(2, false, false, false, true));

            // Slice 3 (bottom-left, 216°): right->2, left->4, up->4, down->3
            Assert.Equal(2, CommandWheelModel.StepDirectional(3, true, false, false, false));
            Assert.Equal(4, CommandWheelModel.StepDirectional(3, false, true, false, false));
            Assert.Equal(4, CommandWheelModel.StepDirectional(3, false, false, true, false));
            Assert.Equal(3, CommandWheelModel.StepDirectional(3, false, false, false, true));

            // Slice 4 (left, 288°): up->0, down->3, right->1, left->4
            Assert.Equal(0, CommandWheelModel.StepDirectional(4, false, false, true, false));
            Assert.Equal(3, CommandWheelModel.StepDirectional(4, false, false, false, true));
            Assert.Equal(1, CommandWheelModel.StepDirectional(4, true, false, false, false));
            Assert.Equal(4, CommandWheelModel.StepDirectional(4, false, true, false, false));

            // Opposing inputs cancel out
            Assert.Equal(2, CommandWheelModel.StepDirectional(2, true, true, false, false));
            Assert.Equal(3, CommandWheelModel.StepDirectional(3, false, false, true, true));
            Assert.Equal(-1, CommandWheelModel.StepDirectional(-1, true, true, false, false));
        }

        [Fact]
        public void WheelBindingsJsonRoundTripsSpecialCharactersAndRejectsMalformed()
        {
            var original = new WheelBindings
            {
                Stick = "T.16000M \"Left\" \\A:12",
                Key = "F8",
                HasStickInput = true,
                StickInput = WheelStickInput.HatOnly,
                HasHoldToOpen = true,
                HoldToOpen = false,
            };
            string json = WheelBindings.ToJson(in original);
            Assert.True(WheelBindings.TryParse(json, out WheelBindings parsed));
            Assert.Equal(original.Stick, parsed.Stick);
            Assert.Equal(original.Key, parsed.Key);
            Assert.True(parsed.HasStickInput);
            Assert.Equal(WheelStickInput.HatOnly, parsed.StickInput);
            Assert.True(parsed.HasHoldToOpen);
            Assert.False(parsed.HoldToOpen);

            var unbound = new WheelBindings { Stick = "", Key = "" };
            Assert.True(WheelBindings.TryParse(WheelBindings.ToJson(in unbound), out WheelBindings parsedUnbound));
            Assert.Equal("", parsedUnbound.Stick);
            Assert.Equal("", parsedUnbound.Key);
            Assert.False(parsedUnbound.HasStickInput);
            Assert.False(parsedUnbound.HasHoldToOpen);

            Assert.False(WheelBindings.TryParse("", out _));
            Assert.False(WheelBindings.TryParse("[]", out _));
            Assert.False(WheelBindings.TryParse("{\"stick\": \"unterminated", out _));
            Assert.False(WheelBindings.TryParse("{\"stick\": 123}", out _));
            Assert.False(WheelBindings.TryParse("{\"holdToOpen\": \"yes\"}", out _));
        }

        [Fact]
        public void VisibleMouseIgnoresStationaryCursorUntilMovedPastThreshold()
        {
            bool armed = false, sticky = false;
            // Cursor parked bottom-left of right-side wheel center (would pick OrbitHere slice 3 if evaluated immediately).
            int hover = CommandWheelModel.StepVisibleMouse(960f, 300f, 960f, 300f, 1536f, 540f, -1, ref armed, ref sticky);
            Assert.Equal(-1, hover);
            Assert.False(armed);

            // Tiny movement under MouseArmPixels (12 px) stays disarmed.
            hover = CommandWheelModel.StepVisibleMouse(968f, 304f, 960f, 300f, 1536f, 540f, hover, ref armed, ref sticky);
            Assert.Equal(-1, hover);
            Assert.False(armed);

            // Moving >= 12 px arms pointer selection and selects slice 3 (OrbitHere).
            hover = CommandWheelModel.StepVisibleMouse(974f, 300f, 960f, 300f, 1536f, 540f, hover, ref armed, ref sticky);
            Assert.Equal(3, hover);
            Assert.True(armed);

            // After HAT/button sets sticky and disarms mouse, unmoved cursor preserves sticky slice 0.
            sticky = true;
            armed = false;
            hover = CommandWheelModel.StepVisibleMouse(974f, 300f, 974f, 300f, 1536f, 540f, 0, ref armed, ref sticky);
            Assert.Equal(0, hover);
            Assert.True(sticky);
            Assert.False(armed);

            // Moving >= 12 px again re-arms mouse and clears sticky selection.
            hover = CommandWheelModel.StepVisibleMouse(990f, 300f, 974f, 300f, 1536f, 540f, hover, ref armed, ref sticky);
            Assert.Equal(3, hover);
            Assert.False(sticky);
            Assert.True(armed);
        }

        [Fact]
        public void CockpitMouseDeltaIgnoresZeroAndNoiseAndSelectsOnMovement()
        {
            float vx = 0f, vy = 0f;
            bool armed = false, sticky = false;

            int hover = CommandWheelModel.StepCockpitMouseDelta(0f, 0f, -1, ref vx, ref vy, ref armed, ref sticky);
            Assert.Equal(-1, hover);
            Assert.False(armed);

            hover = CommandWheelModel.StepCockpitMouseDelta(0.02f, -0.03f, hover, ref vx, ref vy, ref armed, ref sticky);
            Assert.Equal(-1, hover);
            Assert.False(armed);

            // Positive Y delta moves past deadzone and picks slice 0 (FormUp).
            hover = CommandWheelModel.StepCockpitMouseDelta(0f, 5f, hover, ref vx, ref vy, ref armed, ref sticky);
            Assert.Equal(0, hover);
            Assert.True(armed);

            // Sticky selection is not overwritten by zero look delta.
            sticky = true;
            armed = false;
            vx = 0f;
            vy = 0f;
            hover = CommandWheelModel.StepCockpitMouseDelta(0f, 0f, 2, ref vx, ref vy, ref armed, ref sticky);
            Assert.Equal(2, hover);
            Assert.True(sticky);
            Assert.False(armed);

            // Negative X/Y delta arms and selects slice 3 (OrbitHere, bottom-left).
            hover = CommandWheelModel.StepCockpitMouseDelta(-4f, -4f, hover, ref vx, ref vy, ref armed, ref sticky);
            Assert.Equal(3, hover);
            Assert.True(armed);
            Assert.False(sticky);
        }
    }
}
