using System.Globalization;
using NOAvionics;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    /// <summary>COMMAND's compact wingman status cards (3-tab redesign): element/slot badge (<c>A2</c>), airframe icon,
    /// callsign + type, task/state subtitle, Fuel &amp; Ammo mini-bars with percentages, status pill, and a single <c>[›]</c>
    /// inspect button. Element headers show only when more than one element is active. Empty seats collapse into one
    /// <c>+ REQUISITION WINGMAN</c> button.</summary>
    internal sealed partial class WmcTactical
    {
        private const int MaxRows = WcSnapshot.MaxMembers;

        private sealed class RowView
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Fill, Rail, BadgeBox, Icon;
            public Image FuelFill, AmmoFill, PillFill;
            public Image[] CardBorder, PillBorder;
            public TMP_Text Badge, Callsign, Type, Sub, FuelPct, AmmoPct, Pill;
            public AvButton Hit, Inspect;
            public uint Id;
            public int Key = int.MinValue;
            public bool Selected, Styled;
        }

        private sealed class HeaderView
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Rail;
            public TMP_Text Name, Task, Count;
            public int Key = int.MinValue;
            public bool Placed;
        }

        private readonly RowView[] rowViews = new RowView[MaxRows];
        private readonly HeaderView[] headerViews = new HeaderView[ElementRoster.MaxElements];
        private readonly int[] order = new int[MaxRows];
        private GameObject openRoot, emptyRoot, pagerRoot;
        private RectTransform openRect, pagerRect;
        private TMP_Text openText, emptyText, pagerLabel;
        private AvButton pagerPrev, pagerNext;
        private int listPage, pageCount = 1, openKey = -1, pagerKey = int.MinValue;

        private void BuildList()
        {
            for (int e = 0; e < headerViews.Length; e++) headerViews[e] = BuildHeader(e);
            for (int i = 0; i < rowViews.Length; i++) rowViews[i] = BuildRow(i);
            BuildOpenCard();

            pagerRect = Container(page, "TacticalPager", new Rect(x, listTop, width, BezelLayout.Pager));
            pagerRoot = pagerRect.gameObject;
            pagerPrev = AvStyled.Button(pagerRect, new Rect(0f, 0f, 28f, BezelLayout.Pager - 2f), "‹", "btn", () => TurnPage(-1), AvButtonStyle.Quiet);
            pagerNext = AvStyled.Button(pagerRect, new Rect(width - 28f, 0f, 28f, BezelLayout.Pager - 2f), "›", "btn", () => TurnPage(1), AvButtonStyle.Quiet);
            WmcVanillaTheme.ApplyButton(pagerPrev, WmcBtnTone.Quiet);
            WmcVanillaTheme.ApplyButton(pagerNext, WmcBtnTone.Quiet);
            pagerLabel = WmcKit.Text(pagerRect, new Rect(32f, 0f, width - 64f, BezelLayout.Pager - 2f), "row-sub", TextAlignmentOptions.Center);
            ids["tac.list.prev"] = pagerPrev;
            ids["tac.list.next"] = pagerNext;
            pagerRoot.SetActive(false);

            RectTransform empty = Container(page, "TacticalEmpty", new Rect(x, listTop, width, BezelLayout.TacEmptyH));
            emptyRoot = empty.gameObject;
            Image emptyBg = AvKit.Panel(empty, new Rect(0f, 0f, width, BezelLayout.TacEmptyH), WmcVanillaTheme.SurfaceInert);
            emptyBg.raycastTarget = false;
            AvKit.Outline(empty, new Rect(0f, 0f, width, BezelLayout.TacEmptyH), WmcVanillaTheme.Hairline);
            emptyText = WmcKit.Text(empty, new Rect(12f, -5f, width - 144f, 18f), "row-name");
            AvStyled.Label(empty, new Rect(12f, -23f, width - 144f, 15f), "Requisition on WING › SUPPLY or call from wheel.", "row-sub");
            AvButton supply = AvStyled.Button(empty, new Rect(width - 126f, -10f, 118f, 24f), "OPEN SUPPLY", "btn",
                () => WmcPanel.Instance?.OpenSupply());
            WmcVanillaTheme.ApplyButton(supply, WmcBtnTone.Primary);
            supply.WithTooltip("Open WING › SUPPLY to requisition a wingman.");
            ids["tac.list.supply"] = supply;
            emptyRoot.SetActive(false);
        }

        private HeaderView BuildHeader(int e)
        {
            float hh = BezelLayout.TacHeaderPitch - 2f;
            RectTransform rt = Container(page, "TacticalHeader" + e, new Rect(x, listTop, width, hh));
            var v = new HeaderView { Root = rt.gameObject, Rect = rt };
            AvButton hit = WmcUi.Card(rt, new Rect(0f, 0f, width, hh), () => PickElement(e), out _, out v.Rail);
            v.Rail.color = WmcMapOverlay.ElementColor(e);
            hit.WithTooltip("Select this entire element.");
            ids["tac.list.el" + e] = hit;
            v.Name = WmcKit.Text(rt, new Rect(8f, -1f, 132f, hh - 2f), "section-title");
            v.Task = WmcKit.Text(rt, new Rect(144f, -1f, width - 196f, hh - 2f), "row-sub");
            v.Count = WmcKit.Text(rt, new Rect(width - 48f, -1f, 42f, hh - 2f), "row-sub", TextAlignmentOptions.MidlineRight);
            v.Root.SetActive(false);
            return v;
        }

        private RowView BuildRow(int index)
        {
            float ch = BezelLayout.TacCardH;
            RectTransform rt = Container(page, "TacticalRow" + index, new Rect(x, listTop, width, ch));
            var v = new RowView { Root = rt.gameObject, Rect = rt };
            string id = "tac.list.row" + index;

            v.Fill = AvKit.Panel(rt, new Rect(0f, 0f, width, ch), WmcVanillaTheme.SurfaceInert);
            v.Fill.raycastTarget = false;
            v.CardBorder = AvKit.Outline(rt, new Rect(0f, 0f, width, ch), WmcVanillaTheme.Hairline);
            v.Rail = AvStyled.Rail(rt, new Rect(0f, 0f, 3f, ch), "info");

            // Whole card left of [›] selects the wingman (Shift toggles).
            v.Hit = AvKit.HitButton(rt, new Rect(0f, 0f, width - 32f, ch), () => ClickRow(index));
            v.Hit.WithTooltip("Click: select wingman. Shift-click: add/remove from selection.");
            ids[id] = v.Hit;

            // Element/slot badge (e.g. A2, A3, B4)
            v.BadgeBox = AvKit.Panel(rt, new Rect(8f, -7f, 26f, 22f), WmcVanillaTheme.Surface);
            v.BadgeBox.raycastTarget = false;
            AvKit.Outline(rt, new Rect(8f, -7f, 26f, 22f), WmcVanillaTheme.Hairline);
            v.Badge = WmcKit.Text(rt, new Rect(8f, -7f, 26f, 22f), "row-name", TextAlignmentOptions.Center);
            v.Badge.fontSize = 10f;

            // Airframe silhouette
            v.Icon = AvKit.Panel(rt, new Rect(38f, -10f, 16f, 16f), WmcVanillaTheme.TextPrimary);
            v.Icon.raycastTarget = false;
            v.Icon.preserveAspect = true;

            // Identity block (2 compact lines)
            v.Callsign = WmcKit.Text(rt, new Rect(58f, -3f, 102f, 16f), "row-name");
            v.Type = WmcKit.Text(rt, new Rect(160f, -3f, 52f, 16f), "row-sub", TextAlignmentOptions.MidlineRight);
            v.Type.fontSize = 10f;
            v.Sub = WmcKit.Text(rt, new Rect(58f, -19f, 154f, 14f), "row-sub");
            v.Sub.fontSize = 10f;
            v.Sub.overflowMode = TextOverflowModes.Ellipsis;

            // Fuel & Ammo mini-bars + right-aligned tabular %
            const float barX = 230f, barW = 54f, pctX = 288f, pctW = 34f;
            TMP_Text fLbl = WmcKit.Text(rt, new Rect(218f, -4f, 12f, 13f), "row-sub");
            fLbl.text = "F";
            fLbl.fontSize = 9.5f;
            fLbl.color = WmcVanillaTheme.TextMuted;
            v.FuelFill = WmcUi.Bar(rt, new Rect(barX, -9f, barW, 4f));
            v.FuelPct = WmcKit.Text(rt, new Rect(pctX, -4f, pctW, 13f), "row-sub", TextAlignmentOptions.MidlineRight);
            v.FuelPct.fontSize = 10f;

            TMP_Text aLbl = WmcKit.Text(rt, new Rect(218f, -19f, 12f, 13f), "row-sub");
            aLbl.text = "A";
            aLbl.fontSize = 9.5f;
            aLbl.color = WmcVanillaTheme.TextMuted;
            v.AmmoFill = WmcUi.Bar(rt, new Rect(barX, -24f, barW, 4f));
            v.AmmoPct = WmcKit.Text(rt, new Rect(pctX, -19f, pctW, 13f), "row-sub", TextAlignmentOptions.MidlineRight);
            v.AmmoPct.fontSize = 10f;

            // Status pill
            float pillX = 330f, pillW = 90f;
            v.PillFill = AvKit.Panel(rt, new Rect(pillX, -8f, pillW, 20f), WmcVanillaTheme.Surface);
            v.PillFill.raycastTarget = false;
            v.PillBorder = AvKit.Outline(rt, new Rect(pillX, -8f, pillW, 20f), WmcVanillaTheme.Hairline);
            v.Pill = WmcKit.Text(rt, new Rect(pillX + 2f, -8f, pillW - 4f, 20f), "row-name", TextAlignmentOptions.Center);
            v.Pill.fontSize = 10f;

            // Single [›] inspect button per row
            v.Inspect = AvStyled.Button(rt, new Rect(width - 28f, -6f, 24f, 24f), "›", "btn", () => Inspect(index), AvButtonStyle.Quiet);
            WmcVanillaTheme.ApplyButton(v.Inspect, WmcBtnTone.Quiet);
            v.Inspect.WithTooltip("Inspect this aircraft's stores, fuel, hull and log.");
            ids[id + ".inspect"] = v.Inspect;

            v.Root.SetActive(false);
            return v;
        }

        private void BuildOpenCard()
        {
            openRect = Container(page, "TacticalOpen", new Rect(x, listTop, width, BezelLayout.TacOpenH));
            openRoot = openRect.gameObject;
            AvButton hit = WmcUi.Card(openRect, new Rect(0f, 0f, width, BezelLayout.TacOpenH),
                () => WmcPanel.Instance?.OpenSupply(), out _, out Image rail);
            WmcUi.SetRail(rail, "inert");
            hit.WithTooltip("Open WING › SUPPLY to requisition another wingman.");
            ids["tac.list.open0"] = hit;
            openText = WmcKit.Text(openRect, new Rect(10f, -3f, width - 20f, BezelLayout.TacOpenH - 6f), "row-sub", TextAlignmentOptions.Center);
            openText.color = WmcVanillaTheme.TextAccent;
            openRoot.SetActive(false);
        }

        private void ClickRow(int index)
        {
            if (last == null || rowViews[index].Id == 0u) return;
            uint id = rowViews[index].Id;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (shift) last.Selection.Toggle(id);
            else last.Selection.SelectOnly(id);
            last.Rescope();
        }

        private void Inspect(int index)
        {
            if (last == null || rowViews[index].Id == 0u) return;
            WmcPanel.Instance?.Inspect(rowViews[index].Id);
        }

        private void TurnPage(int dir)
        {
            listPage += dir;
            if (listPage < 0) listPage = 0;
            if (listPage >= pageCount) listPage = pageCount - 1;
        }

        private void RefreshList(WmcContext c)
        {
            ElementGroups.Order(c.Rows, c.Count, order);
            int distinctElements = 0;
            int prevEl = -1;
            for (int k = 0; k < c.Count; k++)
            {
                int el = c.Rows[order[k]].Element;
                if (el != prevEl)
                {
                    distinctElements++;
                    prevEl = el;
                }
            }
            bool showHeaders = distinctElements > 1;
            float cap = BezelLayout.CompactListReserve(Reserve);

            // Simple greedy paging over compact cards (headers only when multiple elements exist).
            int perPage = Mathf.Max(1, Mathf.FloorToInt(cap / (showHeaders ? BezelLayout.TacCardPitch + 6f : BezelLayout.TacCardPitch)));
            pageCount = Mathf.Max(1, Mathf.CeilToInt(c.Count / (float)perPage));
            if (listPage >= pageCount) listPage = pageCount - 1;
            if (listPage < 0) listPage = 0;
            int first = listPage * perPage;
            int lastIdx = Mathf.Min(c.Count, first + perPage);

            float y = listTop;
            int r = 0;
            int shownHeaderEl = -1;
            for (int e = 0; e < headerViews.Length; e++) headerViews[e].Placed = false;
            for (int k = first; k < lastIdx && r < rowViews.Length; k++)
            {
                ref SnapshotMember m = ref c.Rows[order[k]];
                if (showHeaders && m.Element != shownHeaderEl)
                {
                    shownHeaderEl = m.Element;
                    HeaderView h = headerViews[m.Element];
                    h.Placed = true;
                    if (!h.Root.activeSelf) h.Root.SetActive(true);
                    h.Rect.anchoredPosition = new Vector2(x, y);
                    FillHeader(h, m.Element, c);
                    y -= BezelLayout.TacHeaderPitch;
                }
                RowView v = rowViews[r++];
                if (!v.Root.activeSelf) v.Root.SetActive(true);
                v.Rect.anchoredPosition = new Vector2(x, y);
                FillRow(v, order[k], c);
                y -= BezelLayout.TacCardPitch;
            }
            for (int e = 0; e < headerViews.Length; e++)
                if (!headerViews[e].Placed && headerViews[e].Root.activeSelf) headerViews[e].Root.SetActive(false);
            for (; r < rowViews.Length; r++)
            {
                rowViews[r].Id = 0u;
                if (rowViews[r].Root.activeSelf) rowViews[r].Root.SetActive(false);
            }

            bool paged = pageCount > 1;
            if (pagerRoot.activeSelf != paged) pagerRoot.SetActive(paged);
            if (paged)
            {
                pagerRect.anchoredPosition = new Vector2(x, y);
                int key = listPage * 100 + pageCount;
                if (key != pagerKey)
                {
                    pagerKey = key;
                    pagerLabel.text = (listPage + 1).ToString(CultureInfo.InvariantCulture) + " / " + pageCount.ToString(CultureInfo.InvariantCulture);
                }
                pagerPrev.SetEnabled(listPage > 0);
                pagerNext.SetEnabled(listPage < pageCount - 1);
                y -= BezelLayout.Pager;
            }

            bool empty = c.Count == 0;
            if (emptyRoot.activeSelf != empty) emptyRoot.SetActive(empty);
            if (empty) WmcKit.Set(emptyText, c.Client && c.Stale ? "WAITING FOR HOST'S WING" : "NO WINGMEN");

            // Collapse all remaining open seats into a single compact button when there is room.
            int open = empty || c.Client || paged ? 0 : Mathf.Max(0, WingService.MaxMembers - c.Count - Pending(c));
            bool showOpen = open > 0 && (listTop - y + BezelLayout.TacOpenH <= cap + 2f);
            if (openRoot.activeSelf != showOpen) openRoot.SetActive(showOpen);
            if (showOpen)
            {
                openRect.anchoredPosition = new Vector2(x, y);
                if (openKey != open)
                {
                    openKey = open;
                    openText.text = "+ REQUISITION WINGMAN (" + open.ToString(CultureInfo.InvariantCulture) + " OPEN) ›";
                }
            }
        }

        private static int Pending(WmcContext c) => !c.Client && SpawnService.Instance != null ? SpawnService.Instance.PendingTotal : 0;

        private void FillHeader(HeaderView h, int e, WmcContext c)
        {
            int count = 0;
            for (int i = 0; i < c.Count; i++)
                if (c.Rows[i].Element == e) count++;
            WingPlanner p = c.Wing != null && !c.Client && c.Wing.Roster.InUse(e) ? c.Wing.PlannerOf(e) : null;
            string name = c.Wing != null && !c.Client ? c.Wing.Roster.Name(e) : ElementRoster.Letter(e);
            int eta = p != null && p.Active ? (int)(p.Lead != null && p.Lead.Speed > 1f ? p.Leg * 100000 + Mathf.RoundToInt(Time.unscaledTime) : p.Leg) : -1;
            int key = count * 1000003 + eta * 31 + (p != null && p.Active ? (int)p.Current.Kind + 1 : 0) + (name?.GetHashCode() ?? 0);
            if (key == h.Key) return;
            h.Key = key;
            string letter = ElementRoster.Letter(e);
            h.Name.text = string.IsNullOrEmpty(name) || name == letter ? "ELEM " + letter : letter + " · " + name;
            h.Name.color = WmcMapOverlay.ElementColor(e);
            h.Task.text = p == null ? (e == 0 ? "FORM · ON YOU" : WmcText.Unknown)
                : !p.Active ? (e == 0 ? "FORM · ON YOU" : "FORM")
                : TaskCard.Short(p.Current, p.Leg, p.Lead != null ? p.Lead.Position : Vec3.Zero, p.Lead != null ? p.Lead.Speed : 0f);
            h.Count.text = count.ToString(CultureInfo.InvariantCulture) + " AC";
        }

        private void FillRow(RowView v, int rowIndex, WmcContext c)
        {
            ref SnapshotMember m = ref c.Rows[rowIndex];
            if (v.Id != m.Id)
            {
                v.Id = m.Id;
                v.Key = int.MinValue;
            }
            bool selected = c.Selection.Contains(m.Id);
            Color elColor = WmcMapOverlay.ElementColor(m.Element);
            if (!v.Styled || v.Selected != selected)
            {
                v.Styled = true;
                v.Selected = selected;
                Color rest = selected ? WmcVanillaTheme.SurfaceSelected : WmcVanillaTheme.SurfaceInert;
                Color hover = selected ? WmcVanillaTheme.SurfaceSelected : WmcVanillaTheme.SurfaceRaised;
                v.Hit.SetRowHighlight(v.Fill, rest, hover);
                Color border = selected ? WmcVanillaTheme.BorderActive : WmcVanillaTheme.Hairline;
                if (v.CardBorder != null)
                    foreach (Image edge in v.CardBorder)
                        if (edge != null) edge.color = border;
                v.BadgeBox.color = selected ? elColor : WmcVanillaTheme.Surface;
                v.Badge.color = selected ? WmcVanillaTheme.TextInk : elColor;
            }

            string state = WingRows.State(m);
            string flagWord = WingRows.Flags(m.Flags);
            string squadron = Plugin.Settings?.SquadronName?.Value ?? "";
            FormationDefinition shape = c.Wing != null && !c.Client ? c.Wing.ShapeOf(m.Element) : null;
            string pairText = WingRows.PairLabel(c.Rows, c.Count, rowIndex, shape?.Element, squadron);
            string pairShort = WingRows.PairRoleShort(c.Rows, c.Count, rowIndex, shape?.Element, squadron);
            WingPlanner p = c.Wing != null && !c.Client && c.Wing.Roster.InUse(m.Element) ? c.Wing.PlannerOf(m.Element) : null;
            string taskText = p != null && p.Active
                ? TaskCard.Short(p.Current, p.Leg, p.Lead != null ? p.Lead.Position : Vec3.Zero, p.Lead != null ? p.Lead.Speed : 0f)
                : null;
            string sub = !string.IsNullOrEmpty(flagWord)
                ? flagWord + " · " + pairShort
                : !string.IsNullOrEmpty(taskText)
                    ? pairShort + " · " + taskText
                    : pairText;
            int key;
            unchecked
            {
                key = m.Slot * 131 + m.Element * 17 + m.Duty * 31 + m.Behaviour * 7 + m.Fuel * 5 + m.Ammo * 3
                    + m.Flags * 11 + state.GetHashCode() + flagWord.GetHashCode() + squadron.GetHashCode() * 19
                    + sub.GetHashCode() * 23 + pairText.GetHashCode() * 29;
            }
            if (key == v.Key) return;
            v.Key = key;

            Unit u = WmcContext.UnitOf(m.Id);
            AircraftDefinition def = u is Aircraft a ? a.definition : null;
            string callsign = u is Aircraft air && !c.Client ? WingPilotRoster.Of(air)?.Callsign : null;
            string badge = SquadronIdentity.Badge(squadron, m.Element, m.Slot + 2)
                ?? (ElementRoster.Letter(m.Element) + (m.Slot + 2).ToString(CultureInfo.InvariantCulture));
            WmcKit.Set(v.Badge, badge);

            Sprite icon = def != null ? IconFactory.Aircraft(def) : null;
            v.Icon.sprite = icon;
            v.Icon.enabled = icon != null;
            WmcKit.Set(v.Callsign, string.IsNullOrEmpty(callsign) ? WingRows.Number(m.Slot) : callsign);
            WmcKit.Set(v.Type, def != null && !string.IsNullOrEmpty(def.code) ? def.code : WmcText.Unknown);

            WmcKit.Set(v.Sub, sub);
            v.Sub.color = !string.IsNullOrEmpty(flagWord) ? WmcVanillaTheme.Warning : WmcVanillaTheme.TextDim;

            // Fuel & Ammo mini-bars
            float fuel = WingRows.Fraction(m.Fuel);
            float ammo = WingRows.Fraction(m.Ammo);
            Color fuelCol = WmcVanillaTheme.LevelColor(WmcStyle.Level(fuel));
            Color ammoCol = WmcVanillaTheme.LevelColor(WmcStyle.Level(ammo));
            WmcUi.SetBar(v.FuelFill, 54f, fuel, fuelCol);
            WmcUi.SetBar(v.AmmoFill, 54f, ammo, ammoCol);
            WmcKit.Set(v.FuelPct, Mathf.RoundToInt(fuel * 100f).ToString(CultureInfo.InvariantCulture) + "%");
            v.FuelPct.color = fuelCol;
            WmcKit.Set(v.AmmoPct, ammo <= 0.004f ? "WIN" : Mathf.RoundToInt(ammo * 100f).ToString(CultureInfo.InvariantCulture) + "%");
            v.AmmoPct.color = ammoCol;

            // Status pill & left rail
            string railClass = WmcStyle.Rail(state);
            Color railCol = WmcVanillaTheme.RailColor(railClass);
            v.Rail.color = railCol;
            WmcKit.Set(v.Pill, state);
            v.Pill.color = railCol;
            v.PillFill.color = new Color(railCol.r * 0.14f, railCol.g * 0.14f, railCol.b * 0.14f, 0.90f);
            if (v.PillBorder != null)
                foreach (Image edge in v.PillBorder)
                    if (edge != null) edge.color = railCol.WithAlpha(0.75f);
        }
    }
}
