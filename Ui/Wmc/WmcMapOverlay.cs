using System.Collections.Generic;
using System.Globalization;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    /// <summary>The map's route layer (spec WMC program §5): every element's task path in the element's colour, the route
    /// draft while WMC is open, numbered points with distance and ETA, orbit rings and an order ping — pooled objects in the
    /// map's icon layer, moved at 5 Hz and when the zoom changes, hidden while the map is minimized. The plan layer (spec bezel v2
    /// §6), while PLAN › ELEMENTS shows or a plan runs: each lane's steps chained from its element, pending ones faded, finished
    /// ones gone, each anchored "B2 CAP · AFTER B1", the selected step wide with its legs numbered; and a CAP or SWEEP drag's live
    /// ring with its radius. Every point goes through <see cref="WmcMapProjection"/>: flat on the game's map, through the camera of
    /// Boscali Summer's 3D relief while it draws (its rings as polygons, redrawn whenever that camera moves).</summary>
    internal sealed class WmcMapOverlay
    {
        private const float NodeSize = 9f, LabelWidth = 190f, LabelHeight = 16f, PingSeconds = 1.2f;
        private const float MiniRadarLegAlpha = 0.38f;
        private const float MiniRadarAwacsRingAlpha = 0.42f;
        private const float MiniRadarRingAlpha = 0.34f;
        private const float MiniRadarWidthScale = 0.78f;
        private const int RingSegments = 32;
        private static readonly Color DraftColor = new Color(1f, 1f, 1f, 0.85f);
        // Element C is violet (spec bezel v2 §6): amber read as a caution rail. A letter badge always goes with the colour.
        private static readonly Color[] Elements =
        {
            new Color(0.22f, 1f, 0.40f), new Color(0.30f, 0.85f, 1f), new Color(0.72f, 0.58f, 1f), new Color(1f, 0.45f, 0.85f),
        };

        private readonly List<RouteLeg> legs = new List<RouteLeg>();
        private readonly List<RouteRing> rings = new List<RouteRing>();
        private readonly List<Color> legColors = new List<Color>();
        private readonly List<Color> ringColors = new List<Color>();
        private readonly List<WmcRouteLineGraphic> lines = new List<WmcRouteLineGraphic>();
        private readonly List<Image> nodes = new List<Image>();
        private readonly List<WmcVectorRingGraphic> ringGraphics = new List<WmcVectorRingGraphic>();
        private readonly List<TMP_Text> ringLabels = new List<TMP_Text>();
        private readonly List<string> ringLabelTexts = new List<string>();
        private readonly List<TMP_Text> labels = new List<TMP_Text>();
        private readonly List<long> labelKeys = new List<long>();
        private readonly List<uint> pathIds = new List<uint>(FormationCatalog.MaxSlots);
        private readonly List<Vec3> taxiScratch = new List<Vec3>(32);
        private Transform layer;
        private WmcVectorRingGraphic ping, ghost;
        private WmcRouteLineGraphic ghostSpoke;
        private TMP_Text ghostLabel;
        private WmcRouteLineGraphic armedLine;
        private TMP_Text armedTag;
        private float ghostRadius = -1f;
        private bool ghostIsAwacs;
        private GlobalPosition pingAt;
        private float pingStart = -1f, nextRefresh, drawnInverse = -1f;
        private int drawnRevision;
        private bool dirty, shown, drawnMaximized;
        private static Sprite disc, ring;

        public int LegCount => legs.Count;
        public int RingCount => rings.Count;

        public static Color ElementColor(int e) => Elements[e >= 0 && e < Elements.Length ? e : 0];

        internal static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);

        /// <summary>The map moved or zoomed (DynamicMap.onMapChanged); scales are checked on the next tick.</summary>
        public void Dirty() => dirty = true;

        public void Ping(GlobalPosition at)
        {
            pingAt = at;
            pingStart = Time.unscaledTime;
        }

        /// <summary>Every frame while the panel is installed.</summary>
        public void Tick(WmcContext c, bool wmcVisible)
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || map.iconLayer == null || !map.iconLayer.activeInHierarchy)
            {
                Hide();
                return;
            }
            bool maximized = DynamicMap.mapMaximized;
            if (!maximized && Plugin.Settings != null && Plugin.Settings.MapMarkers.Value == HighlightMode.Off)
            {
                Hide();
                return;
            }
            if (layer != map.iconLayer.transform) Rebind(map);
            bool showWmc = wmcVisible && maximized;
            if (!shown || maximized != drawnMaximized || Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + WingFidelity.Interval(0.2f);
                Collect(c, showWmc, maximized);
                Draw(map, maximized);
            }
            else if ((dirty && !Mathf.Approximately(Inverse(map), drawnInverse)) || (maximized && WmcMapProjection.Revision != drawnRevision))
            {
                Draw(map, maximized);
            }
            dirty = false;
            if (maximized)
            {
                AnimatePing(map);
                DrawGhost(map, c?.Map);
                DrawArmedLine(map, c, showWmc);
            }
            else
            {
                HideObject(ping);
                HideObject(ghost);
                HideObject(ghostSpoke);
                HideObject(ghostLabel);
                HideObject(armedLine);
                HideObject(armedTag);
            }
        }

        /// <summary>Live dashed rubber-band line from selected wingmen/origin to the cursor while a map mode is armed.</summary>
        private void DrawArmedLine(DynamicMap map, WmcContext c, bool wmcVisible)
        {
            if (!wmcVisible || c == null || c.Map.Mode == MapMode.Off || c.Map.Dragging
                || !WmcMapPointer.TryGet(map, out GlobalPosition cursorPos, out Unit hoverUnit, out _))
            {
                HideObject(armedLine);
                HideObject(armedTag);
                return;
            }
            if (armedLine == null)
            {
                var go = new GameObject("WmcArmedLine", typeof(RectTransform), typeof(WmcRouteLineGraphic));
                var rt = (RectTransform)go.transform;
                rt.SetParent(layer, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.localScale = Vector3.one;
                armedLine = go.GetComponent<WmcRouteLineGraphic>();
                armedLine.raycastTarget = false;
                go.SetActive(false);
            }
            if (armedTag == null)
            {
                armedTag = AvStyled.Label((RectTransform)layer, new Rect(0f, 0f, LabelWidth, LabelHeight), "", "row-sub");
                RectTransform lt = armedTag.rectTransform;
                lt.anchorMin = lt.anchorMax = new Vector2(0.5f, 0.5f);
                lt.pivot = Vector2.zero;
                armedTag.raycastTarget = false;
                armedTag.textWrappingMode = TextWrappingModes.NoWrap;
                armedTag.overflowMode = TextOverflowModes.Overflow;
            }
            float inverse = Inverse(map);
            Vec3 origin = WmcMapInput.From(c, out float speed);
            Vector3 from = At(map, origin.X, origin.Z);
            Vector3 to = At(map, cursorPos.x, cursorPos.z);
            Vector3 d = to - from;
            if (!IsFinite(inverse) || !IsFinite(from) || !IsFinite(to) || !IsFinite(d.magnitude))
            {
                HideObject(armedLine);
                HideObject(armedTag);
                return;
            }

            bool enemyHover = c.Map.Mode == MapMode.Attack && hoverUnit != null && !hoverUnit.disabled
                && DynamicMap.GetFactionMode(hoverUnit.NetworkHQ, false) == FactionMode.Enemy;
            Color col = enemyHover ? WmcVanillaTheme.Alert : WmcVanillaTheme.Warning;
            col.a = 0.85f;

            armedLine.rectTransform.localPosition = from;
            armedLine.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            armedLine.SetSegment(d.magnitude, 1.4f * inverse, nextDashed: true, 8f * inverse, 5f * inverse, nextShowChevron: true, 5f * inverse);
            if (armedLine.color != col) armedLine.color = col;

            float dx = cursorPos.x - origin.X, dz = cursorPos.z - origin.Z;
            float km = Mathf.Sqrt(dx * dx + dz * dz) / 1000f;
            string label = MapOrders.Label(c.Map.Mode);
            if (enemyHover)
                label += " · " + hoverUnit.unitName;
            else
            {
                label += " · " + km.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " km";
                if (speed > 20f)
                {
                    int sec = Mathf.RoundToInt(km * 1000f / speed);
                    label += " · " + (sec / 60).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (sec % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            armedTag.rectTransform.localPosition = to + new Vector3(10f, 6f, 0f) * inverse;
            armedTag.rectTransform.localScale = Vector3.one * inverse;
            armedTag.text = label;
            armedTag.color = col;
            Show(armedLine.gameObject);
            Show(armedTag.gameObject);
        }

        /// <summary>A CAP, SWEEP, or AWACS right-drag: the ring it would guard, its radius spoke, and label, every frame.</summary>
        private void DrawGhost(DynamicMap map, WmcMapInput input)
        {
            if (input == null || !input.Dragging)
            {
                HideObject(ghost);
                HideObject(ghostSpoke);
                HideObject(ghostLabel);
                return;
            }
            if (ghost == null) ghost = MakeVectorRing("WmcAreaGhost", firstSibling: false);
            if (ghostSpoke == null)
            {
                var go = new GameObject("WmcAreaGhostSpoke", typeof(RectTransform), typeof(WmcRouteLineGraphic));
                var rt = (RectTransform)go.transform;
                rt.SetParent(layer, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.localScale = Vector3.one;
                ghostSpoke = go.GetComponent<WmcRouteLineGraphic>();
                ghostSpoke.raycastTarget = false;
                go.SetActive(false);
            }
            if (ghostLabel == null)
            {
                ghostLabel = AvStyled.Label((RectTransform)layer, new Rect(0f, 0f, LabelWidth, LabelHeight), "", "row-sub");
                RectTransform lt = ghostLabel.rectTransform;
                lt.anchorMin = lt.anchorMax = new Vector2(0.5f, 0.5f);
                lt.pivot = new Vector2(0.5f, 0f);
                ghostLabel.alignment = TextAlignmentOptions.Center;
                ghostLabel.raycastTarget = false;
                ghostLabel.textWrappingMode = TextWrappingModes.NoWrap;
                ghostLabel.overflowMode = TextOverflowModes.Overflow;
            }
            float inverse = Inverse(map);
            Vector3 at = At(map, input.DragX, input.DragZ);
            // On the relief the drag's circle is drawn round (the ring it leaves is the true shape).
            float radius = Mathf.Max((At(map, input.DragX + input.DragRadius, input.DragZ) - at).magnitude,
                (At(map, input.DragX, input.DragZ + input.DragRadius) - at).magnitude);
            if (!IsFinite(inverse) || !IsFinite(at) || !IsFinite(radius))
            {
                HideObject(ghost);
                HideObject(ghostSpoke);
                HideObject(ghostLabel);
                return;
            }
            bool isAwacs = input.DragIsAwacs;
            Color tint = isAwacs ? new Color(0.30f, 0.85f, 1f, 0.92f) : new Color(1f, 1f, 1f, 0.9f);
            float drawRadius = Mathf.Max(radius, NodeSize * inverse);
            ghost.rectTransform.localPosition = at;
            ghost.SetRing(drawRadius, (isAwacs ? 1.6f : 1.4f) * inverse, 0.7f * inverse, nextDashed: true, nextFillAlpha: isAwacs ? 0.06f : 0.05f);
            ghost.color = tint;

            Vector3 dir = At(map, input.DragNowX, input.DragNowZ) - at;
            if (IsFinite(dir) && dir.sqrMagnitude > 1e-4f)
            {
                ghostSpoke.rectTransform.localPosition = at;
                ghostSpoke.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                ghostSpoke.SetSegment(drawRadius, 1.3f * inverse, nextDashed: true, 6f * inverse, 4f * inverse, nextShowChevron: false, 0f);
                ghostSpoke.color = tint;
                Show(ghostSpoke.gameObject);
            }
            else
            {
                HideObject(ghostSpoke);
            }

            ghostLabel.rectTransform.localPosition = at + new Vector3(0f, drawRadius + 6f * inverse, 0f);
            ghostLabel.rectTransform.localScale = Vector3.one * inverse;
            ghostLabel.color = tint;
            if (!Mathf.Approximately(ghostRadius, input.DragRadius) || ghostIsAwacs != isAwacs)
            {
                ghostRadius = input.DragRadius;
                ghostIsAwacs = isAwacs;
                string rText = "R " + (input.DragRadius / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " KM";
                ghostLabel.text = isAwacs ? "AWACS · " + rText : rText;
            }
            Show(ghost.gameObject);
            Show(ghostLabel.gameObject);
        }

        private void Collect(WmcContext c, bool wmcVisible, bool maximized)
        {
            legs.Clear();
            rings.Clear();
            legColors.Clear();
            ringColors.Clear();
            bool client = WingNet.ClientOnly || (c != null && c.Client);
            WingService w = WingService.Instance;
            if (w != null && w.Selection != null && !client)
                for (int e = 0; e < ElementRoster.MaxElements; e++)
                {
                    if (!w.Roster.InUse(e)) continue;
                    WingPlanner p = w.PlannerOf(e);
                    if (!p.Active || p.Lead == null) continue;
                    RouteView.Task(p.Current, p.Leg, p.Lead.Position, p.Lead.Speed, legs, rings);
                    while (legColors.Count < legs.Count) legColors.Add(ElementColor(e));
                    while (ringColors.Count < rings.Count) ringColors.Add(ElementColor(e));
                }
            if (maximized && wmcVisible && c != null && c.Draft.Count > 0)
            {
                Vec3 from = WmcMapInput.From(c, out float speed);
                RouteView.Draft(c.Draft, from, speed, legs);
                while (legColors.Count < legs.Count) legColors.Add(DraftColor);
            }
            WingPlans plans = WingPlans.Instance;
            WmcPanel panel = WmcPanel.Instance;
            bool planShowing = maximized && wmcVisible && panel != null && panel.PlanShowing;
            if (w != null && plans != null && !client && (planShowing || plans.Running))
                CollectPlan(w, plans, planShowing ? panel.Plan.SelectedLane : -1, planShowing ? panel.Plan.SelectedStep : -1);
            if (w != null && !client)
                CollectSelectedMemberPaths(w, c, wmcVisible, maximized);
        }

        private void CollectSelectedMemberPaths(WingService w, WmcContext c, bool wmcVisible, bool maximized)
        {
            pathIds.Clear();
            if (maximized && wmcVisible)
            {
                if (c != null && c.Selection.Count > 0)
                {
                    var ids = c.Selection.Ids;
                    for (int i = 0; i < ids.Count; i++)
                        if (!pathIds.Contains(ids[i])) pathIds.Add(ids[i]);
                }
            }
            else
            {
                DynamicMap map = SceneSingleton<DynamicMap>.i;
                List<MapIcon> selectedIcons = map?.selectedIcons;
                if (selectedIcons != null)
                {
                    for (int i = 0; i < selectedIcons.Count; i++)
                    {
                        if (selectedIcons[i] is UnitMapIcon umi && umi.unit is Aircraft a && w.IsMember(a))
                        {
                            uint id = a.persistentID.Id;
                            if (!pathIds.Contains(id)) pathIds.Add(id);
                        }
                    }
                }
            }

            bool miniUnselectedFallback = !maximized && pathIds.Count == 0;
            if (miniUnselectedFallback)
            {
                for (int i = 0; i < w.Members.Count; i++)
                {
                    WingMember m = w.Members[i];
                    if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                    uint id = m.Aircraft.persistentID.Id;
                    if (!pathIds.Contains(id)) pathIds.Add(id);
                }
            }

            if (pathIds.Count == 0) return;

            for (int i = 0; i < pathIds.Count; i++)
            {
                WingMember m = FindMember(w, pathIds[i]);
                if (m == null || m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                int element = w.ElementOf(m);
                string badge = WingMarkers.Badge(element, m.Number) ?? (ElementRoster.Letter(element) + m.Number.ToString(CultureInfo.InvariantCulture));
                WingFrame f = w.FrameOf(m);
                WingPlanner p = w.PlannerOf(element);

                var input = new MemberPathInput
                {
                    Element = element,
                    Badge = badge,
                    Pos = m.Last.Pos,
                    Vel = m.Last.Vel,
                    Fwd = m.Last.Fwd,
                    Speed = m.Last.Speed > 1f ? m.Last.Speed : m.Last.Vel.Horizontal.Length,
                    Behaviour = m.Brain.Mind.Current,
                    InterceptSeconds = m.Brain.LastRejoin.InterceptSeconds,
                };

                if (f != null && m.Brain.Slot >= 0 && m.Brain.Slot < f.Count)
                {
                    SlotTarget slot = f.Slots[m.Brain.Slot];
                    input.HasSlot = true;
                    input.SlotPos = slot.Ref.Pos;
                    input.SlotVel = slot.Ref.Vel;
                    input.HasLeader = !f.LeaderLost;
                    input.LeaderPos = f.Leader.Pos;
                    input.LeaderVel = f.Leader.Vel;
                    input.LeaderTurnRate = f.Leader.TurnRate;
                }

                if (m.Engaged)
                {
                    input.State = MemberPathState.Engaged;
                    Unit target = m.AssignedTarget;
                    if ((target == null || target.disabled) && m.Aircraft.weaponManager != null)
                    {
                        List<Unit> list = m.Aircraft.weaponManager.GetTargetList();
                        if (list != null && list.Count > 0 && list[0] != null && !list[0].disabled)
                            target = list[0];
                    }
                    if (target != null && !target.disabled)
                    {
                        input.HasTarget = true;
                        input.TargetPos = target.GlobalPosition().ToVec3();
                        input.TargetName = target.definition != null && !string.IsNullOrEmpty(target.definition.code)
                            ? target.definition.code : target.unitName;
                    }
                }
                else if (m.Recovery != null)
                {
                    input.State = MemberPathState.Recovering;
                    RecoveryPilot r = m.Recovery;
                    input.IsRefit = r.Intent == RecoveryIntent.Refit;
                    input.IsLanding = r.Phase == RecoveryPhase.Landing;
                    if (r.Field != null && r.Field.Field != null)
                    {
                        input.HasApproach = true;
                        input.ApproachPos = r.ApproachPoint(m.Last);
                        input.FieldPos = r.Field.Field.Center;
                        input.FieldName = r.Field.Field.Name;
                    }
                }
                else if (m.Settle != null)
                {
                    input.State = MemberPathState.Settling;
                    input.SettlePos = m.Settle.Point;
                    input.IsCargo = m.Job != null && m.Job.Task == SettleTask.Cargo;
                    input.IsRescue = m.Job != null && m.Job.Task == SettleTask.Rescue;
                }
                else if (m.OnGround)
                {
                    input.State = MemberPathState.Grounded;
                    GroundPilot g = m.Ground;
                    input.GroundPhase = g.Phase;
                    taxiScratch.Clear();
                    int start = Mathf.Max(0, g.PathProgress);
                    int end = g.PathCount;
                    for (int k = start; k < end; k++) taxiScratch.Add(g.PathPoint(k));
                    if (taxiScratch.Count > 0)
                    {
                        input.TaxiPoints = taxiScratch.ToArray();
                        input.TaxiCount = taxiScratch.Count;
                    }
                    if (g.Field != null && g.Field.Field != null && g.Field.Field.Runways != null
                        && g.Field.RunwayIndex >= 0 && g.Field.RunwayIndex < g.Field.Field.Runways.Length
                        && m.Profile.Class == AirframeClass.FixedWing)
                    {
                        RunwaySample rwy = g.Field.Runway;
                        input.HasRunway = true;
                        input.RunwayStart = g.Field.Reverse ? rwy.End : rwy.Start;
                        input.RunwayEnd = g.Field.Reverse ? rwy.Start : rwy.End;
                    }
                }
                else if (m.Brain.Mind.Current == BehaviourId.Defend)
                {
                    input.State = MemberPathState.Defending;
                }
                else if (p != null && p.Active && p.Current != null)
                {
                    input.State = MemberPathState.Task;
                    input.HasTask = true;
                    input.Task = p.Current;
                    if (p.Lead != null) input.TaskLeadPos = p.Lead.Position;
                }
                else
                {
                    input.State = MemberPathState.Formation;
                }

                if (miniUnselectedFallback && !MemberPathView.ShowUnselectedOnMiniRadar(in input)) continue;
                int legStart = legs.Count, ringStart = rings.Count;
                MemberPathTone tone = MemberPathView.Build(in input, legs, rings);
                Color pathColor = tone == MemberPathTone.Attack ? WingMarkers.TargetColor
                    : tone == MemberPathTone.Caution ? WmcVanillaTheme.Warning
                    : Color.Lerp(ElementColor(element), Color.white, 0.25f);
                for (int j = legStart; j < legs.Count; j++) legColors.Add(pathColor);
                for (int j = ringStart; j < rings.Count; j++) ringColors.Add(pathColor);
            }
        }

        private static WingMember FindMember(WingService w, uint id)
        {
            if (w == null || id == 0u) return null;
            for (int i = 0; i < w.Members.Count; i++)
            {
                WingMember m = w.Members[i];
                if (!m.Released && (object)m.Aircraft != null && m.Aircraft.persistentID.Id == id) return m;
            }
            return null;
        }

        /// <summary>The plan layer: each lane's steps from where its element is, in its colour.</summary>
        private void CollectPlan(WingService w, WingPlans plans, int selLane, int selStep)
        {
            WingPlan plan = plans.Plan;
            PlanRunner r = plans.Runner;
            bool live = r != null && (r.Running || plans.Completed);
            for (int e = 0; e < WingPlan.Lanes; e++)
            {
                var steps = plan.Steps[e];
                if (steps.Count == 0) continue;
                if (!WmcPlan.From(w, e, out float x0, out float z0, out float speed) && !PlanEdit.EndPoint(steps[0], out x0, out z0)) continue;
                Color color = ElementColor(e);
                for (int i = 0; i < steps.Count; i++)
                {
                    PlanStep p = steps[i];
                    StepState st = r != null ? r.State(e, i) : StepState.Pending;
                    bool gone = live && (st == StepState.Done || st == StepState.Skipped), selected = e == selLane && i == selStep;
                    if (!gone)
                    {
                        int first = legs.Count, firstRing = rings.Count;
                        if (p.Kind == PlanKind.Attack)
                        {
                            foreach (uint id in p.Targets ?? new uint[0])
                            {
                                Unit u = WmcContext.UnitOf(id);
                                if (u == null) continue;
                                GlobalPosition t = u.GlobalPosition();
                                legs.Add(new RouteLeg { FromX = x0, FromZ = z0, ToX = t.x, ToZ = t.z, Number = 1, Km = float.NaN, Eta = float.NaN });
                                rings.Add(new RouteRing { X = t.x, Z = t.z, Radius = 400f });
                            }
                        }
                        else if (p.Points != null && p.Points.Length > 0)
                            RouteView.Task(PlanCompile.Order(p, e).Task, 0, new Vec3(x0, 0f, z0), speed, legs, rings);
                        string tag = PlanRules.Name(e, i) + " " + PlanWords.Kind(p.Kind) + " · " + PlanWords.Start(plan, e, i)
                                     + (st == StepState.Held ? " · HELD" : st == StepState.Blocked ? " · BLOCKED" : "");
                        // Review P2: a SWEEP draws its circuit unlabelled and an orbit where the element already is draws no leg: a
                        // zero-length leg at the step's point carries its anchor.
                        bool anchored = false;
                        for (int j = first; j < legs.Count; j++) anchored |= legs[j].Number > 0;
                        if (!anchored && p.Points != null && p.Points.Length > 0)
                            legs.Add(new RouteLeg { FromX = p.Points[0].X, FromZ = p.Points[0].Z, ToX = p.Points[0].X, ToZ = p.Points[0].Z, Number = 1 });
                        float alpha = selected || st == StepState.Running ? 1f : 0.55f;
                        for (int j = first; j < legs.Count; j++)
                        {
                            RouteLeg l = legs[j];
                            // Anchored once, at the step's last point; the selected step keeps its numbered legs.
                            if (j == legs.Count - 1) l.Text = tag;
                            else if (!selected) l.Number = 0;
                            l.Wide = selected;
                            legs[j] = l;
                            Color lc = color;
                            lc.a *= alpha;
                            legColors.Add(lc);
                        }
                        for (int j = firstRing; j < rings.Count; j++)
                        {
                            Color rc = color;
                            rc.a *= alpha;
                            ringColors.Add(rc);
                        }
                    }
                    if (PlanEdit.EndPoint(p, out float ex, out float ez))
                    {
                        x0 = ex;
                        z0 = ez;
                    }
                }
            }
        }

        private static float Inverse(DynamicMap map) => 1f / Mathf.Max(0.01f, map.mapImage.transform.localScale.x);

        private Vector3 At(DynamicMap map, float x, float z, bool allowRelief = true)
        {
            if (!allowRelief)
            {
                float f = map.mapDisplayFactor;
                return new Vector3(x * f, z * f, 0f);
            }
            return WmcMapProjection.At(map, layer, x, z);
        }

        private void Draw(DynamicMap map, bool maximized)
        {
            float inverse = Inverse(map);
            bool relief = maximized && WmcMapProjection.Relief;
            drawnInverse = inverse;
            drawnRevision = maximized ? WmcMapProjection.Revision : 0;
            drawnMaximized = maximized;
            float chevronScale = maximized ? 5.5f : 4.0f;
            int node = 0, line = 0;
            for (int i = 0; i < legs.Count; i++)
            {
                RouteLeg l = legs[i];
                Color color = legColors[i];
                bool activeLeg = l.Active && !l.Closing;
                float width = (activeLeg ? (l.Wide ? 2.4f : 1.7f) : (l.Wide ? 1.8f : 1.25f))
                    * (maximized ? 1f : MiniRadarWidthScale) * inverse;
                Color lineColor = color;
                lineColor.a *= (activeLeg ? 0.88f : l.Closing ? 0.45f : 0.60f) * (maximized ? 1f : MiniRadarLegAlpha);
                Vector3 to = At(map, l.ToX, l.ToZ, maximized);
                Segment(line++, At(map, l.FromX, l.FromZ, maximized), to, width, lineColor,
                    dashed: !activeLeg, showChevron: !l.Closing && !l.NoChevron, inverse: inverse, chevronScale: chevronScale);
                if (!maximized || l.Number <= 0) continue;
                Image n = Node(node);
                n.rectTransform.localPosition = to;
                n.rectTransform.sizeDelta = Vector2.one * NodeSize * inverse;
                if (n.color != color) n.color = color;
                Show(n.gameObject);
                TMP_Text label = Label(node);
                label.rectTransform.localPosition = to + new Vector3(7f, 3f, 0f) * inverse;
                label.rectTransform.localScale = Vector3.one * inverse;
                long key = Key(l);
                if (labelKeys[node] != key)
                {
                    labelKeys[node] = key;
                    label.text = l.Text != null ? l.Text
                        : l.Action == ArrivalAction.None || l.Action == ArrivalAction.Orbit
                        ? RouteView.Label(l) : RouteView.Label(l) + " · " + (l.Action == ArrivalAction.Land ? "LAND" : "CARGO");
                }
                if (label.color != color) label.color = color;
                Show(label.gameObject);
                node++;
            }
            int ringShown = 0, ringLabelShown = 0;
            for (int i = 0; i < rings.Count; i++)
            {
                Color color = ringColors[i];
                RouteRing g = rings[i];
                if (relief)
                {
                    color.a *= g.Awacs ? 0.80f : 0.58f;
                    // Dashed circle on the tilted relief: each arc segment draws the first 62% of its span.
                    float step = 2f * Mathf.PI / RingSegments;
                    for (int k = 0; k < RingSegments; k++)
                    {
                        float a0 = k * step;
                        float a1 = a0 + step * 0.62f;
                        Vector3 p0 = At(map, g.X + Mathf.Cos(a0) * g.Radius, g.Z + Mathf.Sin(a0) * g.Radius);
                        Vector3 p1 = At(map, g.X + Mathf.Cos(a1) * g.Radius, g.Z + Mathf.Sin(a1) * g.Radius);
                        Segment(line++, p0, p1, 1.3f * inverse, color, dashed: false, showChevron: false, inverse: inverse);
                    }
                }
                else
                {
                    color.a *= maximized
                        ? (g.Guard ? 0.65f : g.Awacs ? 0.82f : 0.58f)
                        : (g.Awacs ? MiniRadarAwacsRingAlpha : MiniRadarRingAlpha);
                    WmcVectorRingGraphic r = RingGraphic(ringShown++);
                    r.rectTransform.localPosition = At(map, g.X, g.Z, maximized);
                    float radiusLocal = Mathf.Max(g.Radius * map.mapDisplayFactor, NodeSize * inverse);
                    float ringStroke = (maximized ? (g.Awacs ? 1.6f : 1.4f) : (g.Awacs ? 1.25f : 1.05f)) * inverse;
                    float fillAlpha = maximized
                        ? (g.Guard ? 0.055f : g.Awacs ? 0.04f : 0f)
                        : (g.Awacs ? 0.025f : g.Guard ? 0.02f : 0f);
                    r.SetRing(radiusLocal, ringStroke, 0.7f * inverse, nextDashed: true, nextFillAlpha: fillAlpha);
                    if (r.color != color) r.color = color;
                    Show(r.gameObject);
                }
                if (maximized && !string.IsNullOrEmpty(g.Label))
                {
                    int idx = ringLabelShown++;
                    TMP_Text rLabel = RingLabel(idx);
                    Vector3 top = At(map, g.X, g.Z + g.Radius);
                    rLabel.rectTransform.localPosition = top + new Vector3(0f, 6f, 0f) * inverse;
                    rLabel.rectTransform.localScale = Vector3.one * inverse;
                    if (ringLabelTexts[idx] != g.Label)
                    {
                        ringLabelTexts[idx] = g.Label;
                        rLabel.text = g.Label;
                    }
                    Color labelCol = ringColors[i];
                    if (rLabel.color != labelCol) rLabel.color = labelCol;
                    Show(rLabel.gameObject);
                }
            }
            // Review focus 5: anything past this refresh's counts goes (a merged or finished element leaves nothing).
            for (int i = line; i < lines.Count; i++) HideObject(lines[i]);
            for (int i = node; i < nodes.Count; i++)
            {
                HideObject(nodes[i]);
                HideObject(labels[i]);
            }
            for (int i = ringShown; i < ringGraphics.Count; i++) HideObject(ringGraphics[i]);
            for (int i = ringLabelShown; i < ringLabels.Count; i++) HideObject(ringLabels[i]);
            shown = true;
        }

        private void Segment(int i, Vector3 from, Vector3 to, float width, Color color,
            bool dashed, bool showChevron, float inverse, float chevronScale = 5.5f)
        {
            WmcRouteLineGraphic line = Line(i);
            Vector3 d = to - from;
            float len = d.magnitude;
            if (!IsFinite(from) || !IsFinite(to) || !IsFinite(width) || !IsFinite(inverse) || !IsFinite(len))
            {
                HideObject(line);
                return;
            }
            RectTransform rt = line.rectTransform;
            rt.localPosition = from;
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            line.SetSegment(len, width, dashed, 8f * inverse, 6f * inverse, showChevron, chevronScale * inverse);
            if (line.color != color) line.color = color;
            Show(line.gameObject);
        }

        /// <summary>A label's content: rebuilt only when point, tenth of a km, whole second or action change.</summary>
        private static long Key(in RouteLeg l)
        {
            long km = float.IsNaN(l.Km) ? 0xFFFFF : (long)(l.Km * 10f) & 0xFFFFF;
            long eta = float.IsNaN(l.Eta) ? 0xFFFFF : (long)l.Eta & 0xFFFFF;
            return (((long)l.Number << 44) | (km << 24) | (eta << 4) | (long)l.Action) ^ ((long)(l.Text?.GetHashCode() ?? 0) << 12);
        }

        private void AnimatePing(DynamicMap map)
        {
            if (pingStart < 0f) return;
            float t = (Time.unscaledTime - pingStart) / PingSeconds;
            if (ping == null) ping = MakeVectorRing("WmcPing", firstSibling: false);
            if (t >= 1f)
            {
                pingStart = -1f;
                HideObject(ping);
                return;
            }
            float inverse = Inverse(map);
            Vector3 at = At(map, pingAt.x, pingAt.z);
            if (!IsFinite(inverse) || !IsFinite(at))
            {
                HideObject(ping);
                return;
            }
            ping.rectTransform.localPosition = at;
            ping.SetRing(Mathf.Lerp(12f, 48f, t) * inverse, 1.5f * inverse, 0.75f * inverse, nextDashed: false, nextFillAlpha: 0f);
            ping.color = new Color(1f, 1f, 1f, 1f - t);
            Show(ping.gameObject);
        }

        public void Hide()
        {
            if (!shown && pingStart < 0f) return;
            foreach (WmcRouteLineGraphic i in lines) HideObject(i);
            foreach (Image i in nodes) HideObject(i);
            foreach (TMP_Text t in labels) HideObject(t);
            foreach (WmcVectorRingGraphic i in ringGraphics) HideObject(i);
            foreach (TMP_Text t in ringLabels) HideObject(t);
            HideObject(ping);
            HideObject(ghost);
            HideObject(ghostSpoke);
            HideObject(ghostLabel);
            HideObject(armedLine);
            HideObject(armedTag);
            pingStart = -1f;
            shown = false;
            drawnMaximized = false;
        }

        /// <summary>Drops the pools (a new map, or the panel reset); the objects go with their layer.</summary>
        public void Destroy()
        {
            foreach (WmcRouteLineGraphic i in lines) if (i != null) Object.Destroy(i.gameObject);
            foreach (Image i in nodes) if (i != null) Object.Destroy(i.gameObject);
            foreach (TMP_Text t in labels) if (t != null) Object.Destroy(t.gameObject);
            foreach (WmcVectorRingGraphic i in ringGraphics) if (i != null) Object.Destroy(i.gameObject);
            foreach (TMP_Text t in ringLabels) if (t != null) Object.Destroy(t.gameObject);
            if (ping != null) Object.Destroy(ping.gameObject);
            if (ghost != null) Object.Destroy(ghost.gameObject);
            if (ghostSpoke != null) Object.Destroy(ghostSpoke.gameObject);
            if (ghostLabel != null) Object.Destroy(ghostLabel.gameObject);
            if (armedLine != null) Object.Destroy(armedLine.gameObject);
            if (armedTag != null) Object.Destroy(armedTag.gameObject);
            ghost = null;
            ghostSpoke = null;
            ghostLabel = null;
            armedLine = null;
            armedTag = null;
            ghostRadius = -1f;
            ghostIsAwacs = false;
            lines.Clear();
            nodes.Clear();
            labels.Clear();
            labelKeys.Clear();
            ringGraphics.Clear();
            ringLabels.Clear();
            ringLabelTexts.Clear();
            ping = null;
            layer = null;
            pingStart = -1f;
            shown = false;
            drawnMaximized = false;
        }

        private void Rebind(DynamicMap map)
        {
            Destroy();
            layer = map.iconLayer.transform;
        }

        private WmcRouteLineGraphic Line(int i)
        {
            while (lines.Count <= i)
            {
                var go = new GameObject("WmcRouteLine", typeof(RectTransform), typeof(WmcRouteLineGraphic));
                var rt = (RectTransform)go.transform;
                rt.SetParent(layer, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.localScale = Vector3.one;
                rt.SetAsFirstSibling();
                WmcRouteLineGraphic graphic = go.GetComponent<WmcRouteLineGraphic>();
                graphic.raycastTarget = false;
                go.SetActive(false);
                lines.Add(graphic);
            }
            return lines[i];
        }

        private Image Node(int i)
        {
            while (nodes.Count <= i) nodes.Add(MakeImage("WmcRoutePoint", Disc()));
            return nodes[i];
        }

        private TMP_Text Label(int i)
        {
            while (labels.Count <= i)
            {
                TMP_Text t = AvStyled.Label((RectTransform)layer, new Rect(0f, 0f, LabelWidth, LabelHeight), "", "row-sub");
                RectTransform rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = Vector2.zero;
                t.raycastTarget = false;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Overflow;
                labels.Add(t);
                labelKeys.Add(-1L);
            }
            return labels[i];
        }

        private WmcVectorRingGraphic RingGraphic(int i)
        {
            while (ringGraphics.Count <= i) ringGraphics.Add(MakeVectorRing("WmcOrbitRing", firstSibling: true));
            return ringGraphics[i];
        }

        private TMP_Text RingLabel(int i)
        {
            while (ringLabels.Count <= i)
            {
                TMP_Text t = AvStyled.Label((RectTransform)layer, new Rect(0f, 0f, LabelWidth, LabelHeight), "", "row-sub");
                RectTransform rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0f);
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.overflowMode = TextOverflowModes.Overflow;
                ringLabels.Add(t);
                ringLabelTexts.Add("");
            }
            return ringLabels[i];
        }

        private WmcVectorRingGraphic MakeVectorRing(string name, bool firstSibling)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(WmcVectorRingGraphic));
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            if (firstSibling) rt.SetAsFirstSibling();
            WmcVectorRingGraphic graphic = go.GetComponent<WmcVectorRingGraphic>();
            graphic.raycastTarget = false;
            go.SetActive(false);
            return graphic;
        }

        private Image MakeImage(string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(layer, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.localScale = Vector3.one;
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            img.preserveAspect = sprite != null;
            go.SetActive(false);
            return img;
        }

        private static void Show(GameObject go)
        {
            if (!go.activeSelf) go.SetActive(true);
        }

        private static void HideObject(Component c)
        {
            if (c != null && c.gameObject.activeSelf) c.gameObject.SetActive(false);
        }

        internal static Sprite Disc() => disc != null ? disc : disc = Circle("WmcDisc", 16, 0f);

        internal static Sprite Ring() => ring != null ? ring : ring = Circle("WmcRing", 64, 2f);

        /// <summary>An anti-aliased white disc (<paramref name="stroke"/> 0) or ring, made once.</summary>
        private static Sprite Circle(string name, int size, float stroke)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            float c = size * 0.5f, outer = c - 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c));
                    float a = Mathf.Clamp01(outer - d + 0.5f);
                    if (stroke > 0f) a *= Mathf.Clamp01(d - (outer - stroke) + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply(false, true);
            Sprite s = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            s.name = name;
            s.hideFlags = HideFlags.HideAndDontSave;
            return s;
        }
    }

    /// <summary>Constant-screen-thickness antialiased vector ring (solid or dashed, with optional subtle interior
    /// wash) for map orbit/CAP areas, drag previews, and pings.</summary>
    internal sealed class WmcVectorRingGraphic : MaskableGraphic
    {
        private const int Segments = 64;
        private const int DashCount = 40;
        private const float DashRatio = 0.62f;
        private const int DashSubdivisions = 3;
        private const float MaxRadius = 20000f;

        private float radius;
        private float strokeWidth;
        private float feather;
        private bool dashed;
        private float fillAlpha;

        public void SetRing(float nextRadius, float nextStrokeWidth, float nextFeather,
            bool nextDashed = false, float nextFillAlpha = 0f)
        {
            if (!WmcMapOverlay.IsFinite(nextRadius) || !WmcMapOverlay.IsFinite(nextStrokeWidth)
                || !WmcMapOverlay.IsFinite(nextFeather) || !WmcMapOverlay.IsFinite(nextFillAlpha)
                || nextRadius <= 0f || nextStrokeWidth <= 0f)
            {
                if (radius != 0f)
                {
                    radius = 0f;
                    SetVerticesDirty();
                }
                return;
            }
            nextRadius = Mathf.Min(nextRadius, MaxRadius);
            if (Mathf.Abs(radius - nextRadius) < 0.02f
                && Mathf.Abs(strokeWidth - nextStrokeWidth) < 0.02f
                && Mathf.Abs(feather - nextFeather) < 0.02f
                && dashed == nextDashed
                && Mathf.Abs(fillAlpha - nextFillAlpha) < 0.005f)
                return;
            radius = nextRadius;
            strokeWidth = nextStrokeWidth;
            feather = nextFeather;
            dashed = nextDashed;
            fillAlpha = nextFillAlpha;
            rectTransform.sizeDelta = Vector2.one * ((radius + strokeWidth * 0.5f + feather) * 2f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!WmcMapOverlay.IsFinite(radius) || !WmcMapOverlay.IsFinite(strokeWidth)
                || !WmcMapOverlay.IsFinite(feather) || radius <= 0f || strokeWidth <= 0f) return;

            Color opaque = color;
            Color transparent = new Color(color.r, color.g, color.b, 0f);
            Vector2 center = rectTransform.rect.center;
            float rInner = Mathf.Max(0f, radius - strokeWidth * 0.5f);
            float rOuter = radius + strokeWidth * 0.5f;
            float r0 = Mathf.Max(0f, rInner - feather);
            float r3 = rOuter + feather;

            if (fillAlpha > 0.001f && rInner > 0f)
            {
                Color wash = new Color(color.r, color.g, color.b, color.a * fillAlpha);
                int centerIdx = vh.currentVertCount;
                vh.AddVert(center, wash, Vector2.zero);
                for (int i = 0; i <= Segments; i++)
                {
                    float angle = 2f * Mathf.PI * i / Segments;
                    vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * rInner, wash, Vector2.zero);
                    if (i > 0) vh.AddTriangle(centerIdx, centerIdx + i, centerIdx + i + 1);
                }
            }

            if (!dashed)
            {
                AddArcStrip(vh, center, 0f, 2f * Mathf.PI, Segments, r0, rInner, rOuter, r3, opaque, transparent);
                return;
            }

            float step = 2f * Mathf.PI / DashCount;
            float span = step * DashRatio;
            for (int d = 0; d < DashCount; d++)
            {
                float a0 = d * step;
                AddArcStrip(vh, center, a0, a0 + span, DashSubdivisions, r0, rInner, rOuter, r3, opaque, transparent);
            }
        }

        private static void AddArcStrip(VertexHelper vh, Vector2 center, float startAngle, float endAngle, int subs,
            float r0, float r1, float r2, float r3, Color opaque, Color transparent)
        {
            int baseVert = vh.currentVertCount;
            for (int i = 0; i <= subs; i++)
            {
                float t = (float)i / subs;
                float angle = Mathf.Lerp(startAngle, endAngle, t);
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                vh.AddVert(center + dir * r0, transparent, Vector2.zero);
                vh.AddVert(center + dir * r1, opaque, Vector2.zero);
                vh.AddVert(center + dir * r2, opaque, Vector2.zero);
                vh.AddVert(center + dir * r3, transparent, Vector2.zero);
                if (i == 0) continue;

                int prev = baseVert + (i - 1) * 4;
                int curr = baseVert + i * 4;
                for (int band = 0; band < 3; band++)
                {
                    vh.AddTriangle(prev + band, curr + band, curr + band + 1);
                    vh.AddTriangle(prev + band, curr + band + 1, prev + band + 1);
                }
            }
        }
    }

    /// <summary>Route segment graphic supporting solid active legs, dashed upcoming/closing legs, and a hollow
    /// midpoint directional chevron pointing along +X.</summary>
    internal sealed class WmcRouteLineGraphic : MaskableGraphic
    {
        private const int MaxDashes = 256;
        private const float MaxLength = 50000f;

        private float length;
        private float width;
        private bool dashed;
        private float dashLen;
        private float gapLen;
        private bool showChevron;
        private float chevronSize;

        public void SetSegment(float nextLength, float nextWidth, bool nextDashed,
            float nextDashLen, float nextGapLen, bool nextShowChevron, float nextChevronSize)
        {
            if (!WmcMapOverlay.IsFinite(nextLength) || !WmcMapOverlay.IsFinite(nextWidth)
                || !WmcMapOverlay.IsFinite(nextDashLen) || !WmcMapOverlay.IsFinite(nextGapLen)
                || !WmcMapOverlay.IsFinite(nextChevronSize)
                || nextLength <= 0.01f || nextWidth <= 0.01f)
            {
                if (length != 0f)
                {
                    length = 0f;
                    SetVerticesDirty();
                }
                return;
            }
            nextLength = Mathf.Min(nextLength, MaxLength);
            if (Mathf.Abs(length - nextLength) < 0.05f
                && Mathf.Abs(width - nextWidth) < 0.05f
                && dashed == nextDashed
                && Mathf.Abs(dashLen - nextDashLen) < 0.05f
                && Mathf.Abs(gapLen - nextGapLen) < 0.05f
                && showChevron == nextShowChevron
                && Mathf.Abs(chevronSize - nextChevronSize) < 0.05f)
                return;

            length = nextLength;
            width = nextWidth;
            dashed = nextDashed;
            dashLen = nextDashLen;
            gapLen = nextGapLen;
            showChevron = nextShowChevron;
            chevronSize = nextChevronSize;
            float h = Mathf.Max(width, showChevron ? chevronSize * 2f : width);
            rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, length), h);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!WmcMapOverlay.IsFinite(length) || !WmcMapOverlay.IsFinite(width)
                || length <= 0.01f || width <= 0.01f) return;

            Color c = color;
            float hw = width * 0.5f;
            if (!dashed || dashLen <= 0.05f)
            {
                AddQuad(vh, 0f, length, hw, c);
            }
            else
            {
                float step = dashLen + Mathf.Max(0.05f, gapLen);
                if (!WmcMapOverlay.IsFinite(step) || step <= 0.05f)
                {
                    AddQuad(vh, 0f, length, hw, c);
                }
                else
                {
                    float effDash = dashLen;
                    float rawCount = length / step;
                    if (rawCount > MaxDashes)
                    {
                        step = length / MaxDashes;
                        effDash = Mathf.Min(dashLen, step * 0.62f);
                    }
                    int count = Mathf.Clamp(Mathf.CeilToInt(length / step), 1, MaxDashes);
                    for (int i = 0; i < count; i++)
                    {
                        float x = i * step;
                        float x1 = Mathf.Min(length, x + effDash);
                        if (x1 - x > 0.01f) AddQuad(vh, x, x1, hw, c);
                    }
                }
            }

            if (showChevron && length >= chevronSize * 3.5f)
            {
                float mx = length * 0.5f;
                float strokeHw = Mathf.Max(hw * 0.85f, width * 0.45f);
                var tip = new Vector2(mx + chevronSize * 0.45f, 0f);
                var top = new Vector2(mx - chevronSize * 0.55f, chevronSize * 0.62f);
                var bot = new Vector2(mx - chevronSize * 0.55f, -chevronSize * 0.62f);
                AddStroke(vh, top, tip, strokeHw, c);
                AddStroke(vh, tip, bot, strokeHw, c);
            }
        }

        private static void AddQuad(VertexHelper vh, float x0, float x1, float hw, Color c)
        {
            int b = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, -hw, 0f), c, Vector2.zero);
            vh.AddVert(new Vector3(x0, hw, 0f), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, hw, 0f), c, Vector2.zero);
            vh.AddVert(new Vector3(x1, -hw, 0f), c, Vector2.zero);
            vh.AddTriangle(b, b + 1, b + 2);
            vh.AddTriangle(b, b + 2, b + 3);
        }

        private static void AddStroke(VertexHelper vh, Vector2 a, Vector2 b, float hw, Color c)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-4f) return;
            dir /= len;
            var perp = new Vector2(-dir.y, dir.x) * hw;
            int idx = vh.currentVertCount;
            vh.AddVert(a - perp, c, Vector2.zero);
            vh.AddVert(a + perp, c, Vector2.zero);
            vh.AddVert(b + perp, c, Vector2.zero);
            vh.AddVert(b - perp, c, Vector2.zero);
            vh.AddTriangle(idx, idx + 1, idx + 2);
            vh.AddTriangle(idx, idx + 2, idx + 3);
        }
    }
}
