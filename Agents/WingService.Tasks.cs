using UnityEngine;

namespace WingCommand
{
    /// <summary>Wing tasks (spec M4 §2): the planner flies a virtual lead the formation forms on while a task runs.</summary>
    internal sealed partial class WingService
    {
        public readonly WingPlanner Planner = new WingPlanner();
        private readonly bool[] awacsElements = new bool[ElementRoster.MaxElements];

        /// <summary>An anchor below this is on the surface: a task's lead starts from the wing instead.</summary>
        public static float AnchorAirborneHeight = 5f;

        /// <summary>Gives element A (the whole wing while it is not split) a task (Form cancels it); the refusal carries its
        /// reason.</summary>
        public OrderResult Order(WingTask task) => OrderElement(0, task);

        /// <summary>Whether element <paramref name="e"/> currently flies a dedicated AWACS station task.</summary>
        public bool IsAwacsElement(int e)
        {
            if (e < 0 || e >= ElementRoster.MaxElements) return false;
            if (e > 0 && !Roster.InUse(e)) return false;
            WingPlanner p = PlannerOf(e);
            return p != null && p.Active && p.Current != null && p.Current.Awacs;
        }

        public bool IsAwacs(WingMember m) => m != null && !m.Released && m.Alive && IsAwacsElement(ElementOf(m));

        public bool HasActiveAwacs
        {
            get
            {
                foreach (WingMember m in Members)
                    if (IsAwacs(m)) return true;
                return false;
            }
        }

        public bool HasNonAwacsMembers
        {
            get
            {
                foreach (WingMember m in Members)
                    if (!m.Released && m.Alive && !IsAwacs(m)) return true;
                return false;
            }
        }

        public WingMember ActiveAwacsSpeaker()
        {
            foreach (WingMember m in Members)
                if (IsAwacs(m) && !m.OnGround) return m;
            return null;
        }

        /// <summary>Locks an element onto exclusive non-combat AWACS duty: disengages any fight, holds fire, forces radar on,
        /// and promotes an active jammer to continuous mode.</summary>
        public void ActivateAwacsElement(int e)
        {
            if (e >= 0 && e < awacsElements.Length) awacsElements[e] = true;
            if (e > 0) SetDoctrine(WingDoctrine.Reserve, e);
            foreach (WingMember m in Members)
            {
                if (m.Released || ElementOf(m) != e) continue;
                if (m.Engaged) TakeBack(m, TransitionReason.Commanded);
                SetMemberAxis(m, DoctrineAxis.Targets, (byte)TargetPolicy.Hold);
                SetMemberAxis(m, DoctrineAxis.Radar, (byte)RadarPolicy.On);
                if (!float.IsNaN(m.JamUntil)) m.JamUntil = float.PositiveInfinity;
            }
        }

        private void CleanupAwacsEnding(int e, bool clearMemberOverrides)
        {
            if (e < 0 || e >= awacsElements.Length || (!awacsElements[e] && !IsAwacsElement(e))) return;
            awacsElements[e] = false;
            foreach (WingMember m in Members)
            {
                if (ElementOf(m) != e) continue;
                if (float.IsPositiveInfinity(m.JamUntil)) m.JamUntil = missionTime + EcmSeconds;
                if (clearMemberOverrides && (object)m.Aircraft != null)
                    Settings.Members.Forget(m.Aircraft.persistentID.Id);
            }
            if (clearMemberOverrides && e > 0)
            {
                if (Roster.Name(e) == "AWACS") Roster.ClearName(e);
                Settings.Forget(e);
            }
        }

        /// <summary>Updates the orbit radius of active AWACS elements (all when <paramref name="element"/> &lt; 0).</summary>
        public int SetAwacsOrbitRadius(float radiusMetres, int element = -1)
        {
            float r = AwacsRules.ClampOrbitRadius(radiusMetres);
            int updated = 0;
            for (int e = 0; e < ElementRoster.MaxElements; e++)
            {
                if (element >= 0 && e != element) continue;
                if (!IsAwacsElement(e)) continue;
                WingPlanner p = PlannerOf(e);
                if (p?.Current == null) continue;
                p.Current.OrbitRadius = r;
                updated++;
            }
            return updated;
        }

        /// <summary>Gives element <paramref name="e"/> a task (spec WMC program §3.3); an element other than A forms on its own
        /// lead, started at its members.</summary>
        public OrderResult OrderElement(int e, WingTask task, TransitionReason reason = TransitionReason.Commanded)
        {
            if (task == null || !task.Awacs)
                CleanupAwacsEnding(e, clearMemberOverrides: true);
            if (e > 0)
            {
                // Review P2 I3: an element's Form is its return to A.
                if (task == null || task.Kind == TaskKind.Form)
                {
                    MergeElement(e, reason);
                    return OrderResult.Ok;
                }
                // Review P2 I2: a new task for an idle element starts a fresh lead at its members.
                if (!PlannerOf(e).Active) PlannerOf(e).Reset();
                OrderResult d = PlannerOf(e).Apply(task, Snapshot(e), missionTime, Events, reason);
                if (d.Accepted) WingOf(e)?.ResetLeader();
                Plugin.Logger.LogInfo(d.Accepted
                    ? $"[Wing] element {ElementRoster.Letter(e)}: task {(task != null ? task.Kind : TaskKind.Form)} ordered"
                    : $"[Wing] element {ElementRoster.Letter(e)}: task refused: {d.Reason}");
                return d;
            }
            OrderResult r = Planner.Apply(task, Snapshot(0), missionTime, Events, reason);
            // A task replaces an escort (review M4a I5): the wing forms on the task's lead, with the player's shapes. A
            // plain anchor (the harness's lead, standing in for the player) stays, so Form returns to it.
            if (r.Accepted && task != null && task.Kind != TaskKind.Form && Escorting)
            {
                Anchor = null;
                Escorting = false;
            }
            Plugin.Logger.LogInfo(r.Accepted
                ? $"[Wing] task {(task != null ? task.Kind : TaskKind.Form)} ordered"
                : $"[Wing] task {(task != null ? task.Kind : TaskKind.Form)} refused: {r.Reason}");
            return r;
        }

        /// <summary>SKIP: element <paramref name="e"/>'s route moves on to its next point now (spec WMC program §4).</summary>
        public bool SkipLeg(int e) => PlannerOf(e).Skip(Snapshot(e), missionTime, Events);

        private bool plannerWas;

        /// <summary>The planner flies its lead; when the wing switches between the lead and the player (a task starting or
        /// ending) the leader estimate starts afresh.</summary>
        private void StepPlanner(float dt)
        {
            for (int e = 1; e < ElementRoster.MaxElements; e++)
            {
                if (!Roster.InUse(e)) continue;
                WingPlanner p = PlannerOf(e);
                // An element whose task ended goes back to A at the next frame build (review focus 3).
                if (p.Active) p.Step(Snapshot(e), missionTime, dt, Events);
                Settle(e, p.TakeArrival());
            }
            if (Planner.Active) Planner.Step(Snapshot(0), missionTime, dt, Events);
            Settle(0, Planner.TakeArrival());
            if (Planner.Active == plannerWas) return;
            plannerWas = Planner.Active;
            Wing?.ResetLeader();
        }

        /// <summary>A LAND or CARGO point reached (spec WMC program §4-§5): the element's helicopters settle there.</summary>
        private void Settle(int e, ArrivalAction a)
        {
            if (a != ArrivalAction.Land && a != ArrivalAction.Cargo) return;
            int n = LandHere(a == ArrivalAction.Cargo, out string refusal, m => ElementOf(m) == e);
            if (n == 0) WingToast.Show(Roster.Name(e) + ": cannot land here: " + refusal);
        }

        /// <summary>While a task runs, the wing's collision body 0 is the player's aircraft (flying, not a member), not the
        /// lead's empty point (review M4a C2).</summary>
        private AnchorSample PlayerBody()
        {
            Aircraft p = Player;
            if (!Flying(p) || IsMember(p)) return default;
            return new AnchorSample { Pos = p.GlobalPosition().ToVec3(), Vel = p.rb != null ? p.rb.linearVelocity.ToVec3() : Vec3.Zero, Present = true };
        }

        /// <summary>What the planner sees: members (those recovering apart), the anchor, the airborne members' mean
        /// position and velocity (all members' while none is airborne), the slowest cruise and highest loaded minimum of
        /// the members that are not recovering, the wing's floor and the map's size. Allocation-free.</summary>
        private WingSnapshot Snapshot(int element)
        {
            var s = new WingSnapshot { FloorY = floor != null ? floor.Value : float.NaN, CruiseSpeed = float.MaxValue, AllRotary = true };
            Vec3 sum = Vec3.Zero, vel = Vec3.Zero, allSum = Vec3.Zero, allVel = Vec3.Zero;
            int airborne = 0;
            foreach (WingMember m in Members)
            {
                if (m.Released || ElementOf(m) != element) continue;
                s.Members++;
                if (m.Recovery != null)
                {
                    s.Recovering++;
                    continue;
                }
                allSum += m.Last.Pos;
                allVel += m.Last.Vel;
                s.CruiseSpeed = System.Math.Min(s.CruiseSpeed, m.Profile.CruiseSpeed);
                s.MinSpeed = System.Math.Max(s.MinSpeed, m.Profile.MinimumSpeed(1f));
                s.AllRotary &= m.Profile.Class == AirframeClass.Rotary;
                if (m.OnGround) continue;
                sum += m.Last.Pos;
                vel += m.Last.Vel;
                airborne++;
                s.WingAirborne = true;
            }
            int active = s.Members - s.Recovering;
            if (active == 0)
            {
                s.CruiseSpeed = 0f;
                s.AllRotary = false;
            }
            if (airborne > 0)
            {
                s.Centroid = sum * (1f / airborne);
                s.MeanVel = vel * (1f / airborne);
            }
            else if (active > 0)
            {
                s.Centroid = allSum * (1f / active);
                s.MeanVel = allVel * (1f / active);
            }
            // Element A starts a task's lead from the player (or the anchor); another element from its own members.
            Unit u = element > 0 ? null : Anchor != null ? Anchor : (Unit)Player;
            if (Alive(u))
            {
                s.AnchorPresent = true;
                s.AnchorPos = u.GlobalPosition().ToVec3();
                s.AnchorVel = u.rb != null ? u.rb.linearVelocity.ToVec3() : Vec3.Zero;
                Transform t = u.transform;
                s.AnchorFwd = t.forward.ToVec3();
                // Bank as SignedAngle(Cross(up, fwd), right, fwd), the project's rule.
                s.AnchorBankDeg = u is Aircraft ? Vector3.SignedAngle(Vector3.Cross(Vector3.up, t.forward), t.right, t.forward) : 0f;
                s.AnchorAirborne = u is Aircraft a && a.radarAlt > AnchorAirborneHeight;
            }
            var map = NetworkSceneSingleton<LevelInfo>.i != null ? NetworkSceneSingleton<LevelInfo>.i.LoadedMapSettings : null;
            if (map != null)
            {
                s.MapHalfX = map.MapSize.x * 0.5f;
                s.MapHalfZ = map.MapSize.y * 0.5f;
            }
            return s;
        }
    }
}
