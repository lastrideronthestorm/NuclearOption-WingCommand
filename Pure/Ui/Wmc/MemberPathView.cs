#pragma warning disable CS0649
using System;
using System.Collections.Generic;

namespace WingCommand
{
    internal enum MemberPathState : byte { Formation, Task, Engaged, Recovering, Settling, Grounded, Defending }

    internal enum MemberPathTone : byte { Element, Attack, Caution }

    internal struct MemberPathInput
    {
        public int Element;
        public string Badge;
        public MemberPathState State;
        public Vec3 Pos, Vel, Fwd;
        public float Speed;
        public BehaviourId Behaviour;
        public bool HasSlot;
        public Vec3 SlotPos, SlotVel;
        public bool HasLeader;
        public Vec3 LeaderPos, LeaderVel;
        public float LeaderTurnRate;
        public float InterceptSeconds;
        public bool HasTask;
        public WingTask Task;
        public Vec3 TaskLeadPos;
        public bool HasTarget;
        public Vec3 TargetPos;
        public string TargetName;
        public bool HasApproach;
        public Vec3 ApproachPos, FieldPos;
        public string FieldName;
        public bool IsRefit, IsLanding;
        public Vec3 SettlePos;
        public bool IsCargo, IsRescue;
        public GroundPhase GroundPhase;
        public Vec3[] TaxiPoints;
        public int TaxiCount;
        public bool HasRunway;
        public Vec3 RunwayStart, RunwayEnd;
    }

    /// <summary>Engine-free projected flight path for a selected wingman across every state (formation, rejoin, task/orbit,
    /// combat, missile evasion, RTB/refit recovery, settle, and ground taxi/takeoff).</summary>
    internal static class MemberPathView
    {
        private const int CurveSegments = 4;
        private const int ContinuationSegments = 2;
        private const float EngagedSeconds = 15f;
        private const float DefendSeconds = 12f;
        private const float FormationArcSeconds = 20f;
        private const float ContinuationSeconds = 12f;
        private const float MaxRejoinSeconds = 25f;
        private const float TaskJoinThreshold = 250f;
        private const float FormationJoinThreshold = 200f;
        private const float OrbitArcRad = (float)(Math.PI / 4.0);
        private const float TaxiSkipMetres = 25f;
        private const float ClimbOutMetres = 2500f;
        private const float LiftOffMetres = 1200f;
        private const float GroundRejoinThreshold = 300f;
        private const float TargetRingRadius = 400f;
        private const float ApproachRingRadius = 500f;
        private const float SettleRingRadius = 250f;

        /// <summary>Whether an unselected wingman's path should render on the HUD mini-radar: shows active maneuvers and
        /// transitions (rejoining, task/AWACS, combat, evading, RTB/refit, settling, grounded, hold-overhead) while suppressing
        /// close-in steady formation arcs right beside the player to avoid clutter.</summary>
        public static bool ShowUnselectedOnMiniRadar(in MemberPathInput m)
        {
            if (m.State != MemberPathState.Formation) return true;
            if (m.Behaviour == BehaviourId.HoldOverhead) return true;
            return m.HasSlot && HorizontalDist(m.Pos, m.SlotPos) > FormationJoinThreshold;
        }

        public static MemberPathTone Build(in MemberPathInput m, List<RouteLeg> legs, List<RouteRing> rings)
        {
            string badge = string.IsNullOrEmpty(m.Badge) ? "W" : m.Badge;
            float speed = m.Speed > 1f ? m.Speed : m.Vel.Horizontal.Length;
            switch (m.State)
            {
                case MemberPathState.Engaged:
                    BuildEngaged(m, badge, speed, legs, rings);
                    return MemberPathTone.Attack;
                case MemberPathState.Defending:
                    BuildDefending(m, badge, speed, legs);
                    return MemberPathTone.Caution;
                case MemberPathState.Recovering:
                    BuildRecovering(m, badge, speed, legs, rings);
                    return MemberPathTone.Caution;
                case MemberPathState.Settling:
                    BuildSettling(m, badge, speed, legs, rings);
                    return MemberPathTone.Caution;
                case MemberPathState.Grounded:
                    BuildGrounded(m, badge, speed, legs);
                    return MemberPathTone.Element;
                case MemberPathState.Task:
                    BuildTask(m, badge, speed, legs);
                    return MemberPathTone.Element;
                default:
                    BuildFormation(m, badge, speed, legs, rings);
                    return MemberPathTone.Element;
            }
        }

        private static void BuildEngaged(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs, List<RouteRing> rings)
        {
            if (m.HasTarget)
            {
                float d = HorizontalDist(m.Pos, m.TargetPos);
                string who = string.IsNullOrEmpty(m.TargetName) ? "" : " " + m.TargetName;
                legs.Add(new RouteLeg
                {
                    FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.TargetPos.X, ToZ = m.TargetPos.Z,
                    Number = 1, Km = d / 1000f, Eta = Eta(d, speed), Active = true, Wide = true,
                    Text = badge + " · ATK" + who + " · " + WmcText.Km(d) + EtaSuffix(d, speed),
                });
                rings.Add(new RouteRing { X = m.TargetPos.X, Z = m.TargetPos.Z, Radius = TargetRingRadius });
                return;
            }
            Vec3 dir = Direction(m.Vel, m.Fwd);
            float dist = Math.Max(speed, 60f) * EngagedSeconds;
            legs.Add(new RouteLeg
            {
                FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.Pos.X + dir.X * dist, ToZ = m.Pos.Z + dir.Z * dist,
                Number = 1, Km = dist / 1000f, Eta = EngagedSeconds, Active = true, Wide = true,
                Text = badge + " · FIGHT",
            });
        }

        private static void BuildDefending(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs)
        {
            Vec3 dir = Direction(m.Vel, m.Fwd);
            float dist = Math.Max(speed, 60f) * DefendSeconds;
            legs.Add(new RouteLeg
            {
                FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.Pos.X + dir.X * dist, ToZ = m.Pos.Z + dir.Z * dist,
                Number = 1, Km = dist / 1000f, Eta = DefendSeconds, Active = true, Wide = true,
                Text = badge + " · EVADE",
            });
        }

        private static void BuildRecovering(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs, List<RouteRing> rings)
        {
            string tag = m.IsRefit ? "REFIT" : "RTB";
            if (m.IsLanding)
            {
                float d = HorizontalDist(m.Pos, m.FieldPos);
                legs.Add(new RouteLeg
                {
                    FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.FieldPos.X, ToZ = m.FieldPos.Z,
                    Number = 1, Km = d / 1000f, Eta = Eta(d, speed), Active = true, Wide = true,
                    Text = badge + " · " + tag + " LAND · " + WmcText.Km(d),
                });
                return;
            }
            if (!m.HasApproach) return;
            float d1 = HorizontalDist(m.Pos, m.ApproachPos);
            legs.Add(new RouteLeg
            {
                FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.ApproachPos.X, ToZ = m.ApproachPos.Z,
                Number = 1, Km = d1 / 1000f, Eta = Eta(d1, speed), Active = true, Wide = true,
                Text = badge + " · " + tag + " · " + WmcText.Km(d1) + EtaSuffix(d1, speed),
            });
            float d2 = HorizontalDist(m.ApproachPos, m.FieldPos);
            legs.Add(new RouteLeg
            {
                FromX = m.ApproachPos.X, FromZ = m.ApproachPos.Z, ToX = m.FieldPos.X, ToZ = m.FieldPos.Z,
                Number = 2, Km = (d1 + d2) / 1000f, Eta = float.NaN, Active = false,
                Text = string.IsNullOrEmpty(m.FieldName) ? "LAND" : m.FieldName,
            });
            rings.Add(new RouteRing { X = m.ApproachPos.X, Z = m.ApproachPos.Z, Radius = ApproachRingRadius });
        }

        private static void BuildSettling(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs, List<RouteRing> rings)
        {
            string tag = m.IsRescue ? "SAR" : m.IsCargo ? "CARGO" : "LAND";
            float d = HorizontalDist(m.Pos, m.SettlePos);
            legs.Add(new RouteLeg
            {
                FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.SettlePos.X, ToZ = m.SettlePos.Z,
                Number = 1, Km = d / 1000f, Eta = Eta(d, speed), Active = true, Wide = true,
                Text = badge + " · " + tag + " · " + WmcText.Km(d) + EtaSuffix(d, speed),
            });
            rings.Add(new RouteRing { X = m.SettlePos.X, Z = m.SettlePos.Z, Radius = SettleRingRadius });
        }

        private static void BuildGrounded(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs)
        {
            float px = m.Pos.X, pz = m.Pos.Z;
            int taxiCount = m.TaxiPoints != null ? Math.Min(m.TaxiCount, m.TaxiPoints.Length) : 0;
            for (int i = 0; i < taxiCount; i++)
            {
                Vec3 pt = m.TaxiPoints[i];
                if (Distance(px, pz, pt.X, pt.Z) < TaxiSkipMetres) continue;
                legs.Add(new RouteLeg
                {
                    FromX = px, FromZ = pz, ToX = pt.X, ToZ = pt.Z,
                    Number = 0, Km = float.NaN, Eta = float.NaN, Active = false, NoChevron = true,
                });
                px = pt.X;
                pz = pt.Z;
            }

            float climbX, climbZ;
            if (m.HasRunway)
            {
                if (Distance(px, pz, m.RunwayStart.X, m.RunwayStart.Z) >= TaxiSkipMetres)
                {
                    legs.Add(new RouteLeg
                    {
                        FromX = px, FromZ = pz, ToX = m.RunwayStart.X, ToZ = m.RunwayStart.Z,
                        Number = 0, Km = float.NaN, Eta = float.NaN, Active = false, NoChevron = true,
                    });
                    px = m.RunwayStart.X;
                    pz = m.RunwayStart.Z;
                }
                Vec3 rwyDir = (m.RunwayEnd - m.RunwayStart).Horizontal;
                rwyDir = rwyDir.SqrLength > 1e-4f ? rwyDir.Normalized : Direction(m.Vel, m.Fwd);
                legs.Add(new RouteLeg
                {
                    FromX = px, FromZ = pz, ToX = m.RunwayEnd.X, ToZ = m.RunwayEnd.Z,
                    Number = 0, Km = float.NaN, Eta = float.NaN, Active = true, Wide = true, NoChevron = true,
                });
                climbX = m.RunwayEnd.X + rwyDir.X * ClimbOutMetres;
                climbZ = m.RunwayEnd.Z + rwyDir.Z * ClimbOutMetres;
                legs.Add(new RouteLeg
                {
                    FromX = m.RunwayEnd.X, FromZ = m.RunwayEnd.Z, ToX = climbX, ToZ = climbZ,
                    Number = 1, Km = ClimbOutMetres / 1000f, Eta = float.NaN, Active = true, Wide = true,
                    Text = badge + " · TAKEOFF",
                });
            }
            else
            {
                Vec3 fwd = Direction(m.Vel, m.Fwd);
                climbX = m.Pos.X + fwd.X * LiftOffMetres;
                climbZ = m.Pos.Z + fwd.Z * LiftOffMetres;
                legs.Add(new RouteLeg
                {
                    FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = climbX, ToZ = climbZ,
                    Number = 1, Km = LiftOffMetres / 1000f, Eta = float.NaN, Active = true, Wide = true,
                    Text = badge + " · LIFTOFF",
                });
            }

            if (m.HasSlot)
            {
                float dJoin = Distance(climbX, climbZ, m.SlotPos.X, m.SlotPos.Z);
                if (dJoin > GroundRejoinThreshold)
                {
                    legs.Add(new RouteLeg
                    {
                        FromX = climbX, FromZ = climbZ, ToX = m.SlotPos.X, ToZ = m.SlotPos.Z,
                        Number = 2, Km = dJoin / 1000f, Eta = Eta(dJoin, speed), Active = false,
                        Text = badge + " · REJOIN · " + WmcText.Km(dJoin),
                    });
                }
            }
        }

        private static void BuildTask(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs)
        {
            if (!m.HasSlot) return;
            float dSlot = HorizontalDist(m.Pos, m.SlotPos);
            if (dSlot > TaskJoinThreshold)
            {
                float dur = Math.Max(1f, !float.IsNaN(m.InterceptSeconds) && m.InterceptSeconds > 0f
                    ? Math.Min(MaxRejoinSeconds, m.InterceptSeconds)
                    : Math.Min(MaxRejoinSeconds, dSlot / Math.Max(speed, 50f)));
                string role = m.Task != null && m.Task.Awacs ? "AWACS" : "JOIN";
                string label = badge + " · " + role + " · " + WmcText.Km(dSlot) + EtaSuffix(dSlot, speed);
                AddCaptureCurve(m.Pos, m.Vel, m.SlotPos, m.SlotVel, dur, dSlot, Eta(dSlot, speed), label, legs);
                return;
            }
            if (!m.HasTask || m.Task == null || m.Task.Kind != TaskKind.Orbit || m.Task.Points == null || m.Task.Points.Length == 0)
                return;
            Waypoint c = m.Task.Points[0];
            float dx = m.Pos.X - c.X, dz = m.Pos.Z - c.Z;
            float r = (float)Math.Sqrt(dx * dx + dz * dz);
            float baseAngle = r > 1f ? (float)Math.Atan2(dz, dx) : 0f;
            float orbitR = Math.Max(r, 300f);
            // Left (CCW) increases angle in (X, Z) plane; right (CW) decreases it.
            float sign = m.Task.Left ? 1f : -1f;
            float px = m.Pos.X, pz = m.Pos.Z;
            string orbitLabel = badge + " · " + (m.Task.Awacs ? "AWACS" : "ORBIT");
            for (int i = 1; i <= CurveSegments; i++)
            {
                float a = baseAngle + sign * OrbitArcRad * i / CurveSegments;
                float nx = c.X + (float)Math.Cos(a) * orbitR;
                float nz = c.Z + (float)Math.Sin(a) * orbitR;
                bool last = i == CurveSegments;
                legs.Add(new RouteLeg
                {
                    FromX = px, FromZ = pz, ToX = nx, ToZ = nz,
                    Number = last ? 1 : 0, Km = last ? orbitR * OrbitArcRad / 1000f : float.NaN, Eta = float.NaN,
                    Active = true, Wide = true, NoChevron = i != 2,
                    Text = last ? orbitLabel : null,
                });
                px = nx;
                pz = nz;
            }
        }

        private static void BuildFormation(in MemberPathInput m, string badge, float speed, List<RouteLeg> legs, List<RouteRing> rings)
        {
            if (m.Behaviour == BehaviourId.HoldOverhead && m.HasLeader)
            {
                float r = HoldOrbit.RadiusFor(Math.Max(speed, 60f));
                rings.Add(new RouteRing { X = m.LeaderPos.X, Z = m.LeaderPos.Z, Radius = r, Label = badge + " · HOLD" });
                float d = HorizontalDist(m.Pos, m.LeaderPos);
                if (d > r)
                {
                    legs.Add(new RouteLeg
                    {
                        FromX = m.Pos.X, FromZ = m.Pos.Z, ToX = m.LeaderPos.X, ToZ = m.LeaderPos.Z,
                        Number = 1, Km = d / 1000f, Eta = Eta(d, speed), Active = true, Wide = true,
                        Text = badge + " · HOLD · " + WmcText.Km(d) + EtaSuffix(d, speed),
                    });
                }
                return;
            }
            if (!m.HasSlot) return;
            float dSlot = HorizontalDist(m.Pos, m.SlotPos);
            if (dSlot > FormationJoinThreshold)
            {
                float tInt = !float.IsNaN(m.InterceptSeconds) && m.InterceptSeconds > 0f
                    ? Math.Min(MaxRejoinSeconds, m.InterceptSeconds)
                    : Math.Min(MaxRejoinSeconds, dSlot / Math.Max(speed, 50f));
                tInt = Math.Max(1f, tInt);
                float turnRate = m.HasLeader ? m.LeaderTurnRate : 0f;
                float lvx = m.HasLeader ? m.LeaderVel.X : 0f;
                float lvz = m.HasLeader ? m.LeaderVel.Z : 0f;
                (float ax, float _, float az) = m.HasLeader
                    ? FormationTracking.Arc(lvx, 0f, lvz, turnRate, tInt)
                    : (0f, 0f, 0f);
                var futureSlot = new Vec3(m.SlotPos.X + ax, m.SlotPos.Y, m.SlotPos.Z + az);
                string label = badge + " · REJOIN · " + WmcText.Km(dSlot) + EtaSuffix(dSlot, speed);
                AddCaptureCurve(m.Pos, m.Vel, futureSlot, m.SlotVel, tInt, dSlot, Eta(dSlot, speed), label, legs);
                if (m.HasLeader && (lvx * lvx + lvz * lvz) > 1f)
                {
                    float px = futureSlot.X, pz = futureSlot.Z;
                    for (int i = 1; i <= ContinuationSegments; i++)
                    {
                        float t = ContinuationSeconds * i / ContinuationSegments;
                        (float cx, float _, float cz) = FormationTracking.Arc(lvx, 0f, lvz, turnRate, t);
                        float nx = futureSlot.X + cx, nz = futureSlot.Z + cz;
                        legs.Add(new RouteLeg
                        {
                            FromX = px, FromZ = pz, ToX = nx, ToZ = nz,
                            Number = 0, Km = float.NaN, Eta = float.NaN,
                            Active = false, Wide = false, NoChevron = true,
                        });
                        px = nx;
                        pz = nz;
                    }
                }
                return;
            }

            float vx = m.HasLeader && m.LeaderVel.Horizontal.SqrLength > 1f ? m.LeaderVel.X : m.Vel.X;
            float vz = m.HasLeader && m.LeaderVel.Horizontal.SqrLength > 1f ? m.LeaderVel.Z : m.Vel.Z;
            float rate = m.HasLeader ? m.LeaderTurnRate : 0f;
            if (vx * vx + vz * vz < 1f)
            {
                Vec3 fwd = Direction(m.Vel, m.Fwd);
                float sp = Math.Max(speed, 60f);
                vx = fwd.X * sp;
                vz = fwd.Z * sp;
                rate = 0f;
            }
            float fx = m.Pos.X, fz = m.Pos.Z;
            string formLabel = badge + " · FORM";
            for (int i = 1; i <= CurveSegments; i++)
            {
                float t = FormationArcSeconds * i / CurveSegments;
                (float cx, float _, float cz) = FormationTracking.Arc(vx, 0f, vz, rate, t);
                float nx = m.Pos.X + cx, nz = m.Pos.Z + cz;
                bool last = i == CurveSegments;
                legs.Add(new RouteLeg
                {
                    FromX = fx, FromZ = fz, ToX = nx, ToZ = nz,
                    Number = last ? 1 : 0, Km = float.NaN, Eta = float.NaN,
                    Active = true, Wide = true, NoChevron = i != 1,
                    Text = last ? formLabel : null,
                });
                fx = nx;
                fz = nz;
            }
        }

        private static void AddCaptureCurve(Vec3 from, Vec3 ownVel, Vec3 to, Vec3 slotVel, float duration,
            float distM, float eta, string endLabel, List<RouteLeg> legs)
        {
            float tx = to.X - from.X, tz = to.Z - from.Z;
            float px = from.X, pz = from.Z;
            for (int i = 1; i <= CurveSegments; i++)
            {
                float t = duration * i / CurveSegments;
                float nx, nz;
                if (i == CurveSegments)
                {
                    nx = to.X;
                    nz = to.Z;
                }
                else
                {
                    (float ox, float oz) = FormationTracking.Capture(tx, tz, ownVel.X, ownVel.Z, slotVel.X, slotVel.Z, duration, t);
                    nx = from.X + ox;
                    nz = from.Z + oz;
                }
                bool last = i == CurveSegments;
                legs.Add(new RouteLeg
                {
                    FromX = px, FromZ = pz, ToX = nx, ToZ = nz,
                    Number = last ? 1 : 0, Km = last ? distM / 1000f : float.NaN, Eta = last ? eta : float.NaN,
                    Active = true, Wide = true, NoChevron = i != 2,
                    Text = last ? endLabel : null,
                });
                px = nx;
                pz = nz;
            }
        }

        private static Vec3 Direction(in Vec3 vel, in Vec3 fwd)
        {
            Vec3 vh = vel.Horizontal;
            if (vh.SqrLength > 1f) return vh.Normalized;
            Vec3 fh = fwd.Horizontal;
            if (fh.SqrLength > 1e-4f) return fh.Normalized;
            return Vec3.Forward;
        }

        private static float HorizontalDist(in Vec3 a, in Vec3 b) => Distance(a.X, a.Z, b.X, b.Z);

        private static float Distance(float x0, float z0, float x1, float z1)
        {
            float dx = x1 - x0, dz = z1 - z0;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static float Eta(float metres, float speed) => speed > 1f ? metres / speed : float.NaN;

        private static string EtaSuffix(float metres, float speed)
        {
            float s = Eta(metres, speed);
            return float.IsNaN(s) ? "" : " · " + WmcText.Clock(s);
        }
    }
}
