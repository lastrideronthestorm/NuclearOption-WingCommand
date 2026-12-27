using System.Collections.Generic;
using NOAvionics;
using NOAvionics.Ui;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WingCommand
{
    /// <summary>LOADOUT (spec WMC rebuild §LOADOUT), the 0.9 v2 page with its critique fixed: a build card that says it is a saved
    /// preset (SUPPLY's FIT flies it), airframe tiles, a template bar (NEW · COPY · gap · DELETE, two-press), a HARDPOINTS table where a
    /// station is one row everywhere and only CLEAR empties one, a store popup beside its row, and a LIVERY pinned per airframe that
    /// the spawn now wears. Templates and liveries live in this machine's config, so a client edits its own.</summary>
    internal sealed partial class WmcLoadout : IWmcPage
    {
        private readonly Dictionary<string, AvButton> ids;
        private RectTransform page, content;
        private Rect body;
        private float width;
        private WmcScroll scroll;
        private bool client;

        // What is being edited.
        private AircraftDefinition airframe;
        private StationLayout layout;
        private LoadoutTemplateRecord current;
        private readonly Dictionary<string, string> editing = new Dictionary<string, string>();
        private readonly List<string> keys = new List<string>();
        private FactionHQ hq;
        private MissionFacts mission;
        private FitSummary summary;
        private StoreFacts[] setFacts = new StoreFacts[0];
        private readonly List<AircraftDefinition> airframes = new List<AircraftDefinition>();

        private int pageKey = int.MinValue;
        private string hint, alert;

        public WmcLoadout(Dictionary<string, AvButton> controls) => ids = controls;

        public string Hint => hint;

        public string Alert => alert;

        public void Build(RectTransform pageRoot, Rect shellBody)
        {
            page = pageRoot;
            body = WmcUi.Page(page, shellBody, shellBody.height);
            width = body.width;
            float view = BezelLayout.LoadoutView(shellBody.height);
            scroll = WmcScroll.Build(page, new Rect(body.x, body.y, width + 8f, view), "LoadoutScroll");
            content = scroll.Content;
            rowsPerPage = BezelLayout.HardpointRows(shellBody.height);
            BuildCard(content);
            BuildTiles(content, -(BezelLayout.CardH + BezelLayout.BlockGap));
            BuildTemplateBar(content, -(BezelLayout.CardH + BezelLayout.BlockGap + BezelLayout.SectionHead + BezelLayout.HeadGap
                + BezelLayout.LoadoutTiles + BezelLayout.BlockGap));
            BuildHardpoints(content, -BezelLayout.HardpointsTop);
            BuildLivery(body.y - view);
            footer = new WmcFooter(scroll, liveryRoot, new Rect(body.x, body.y, width + 8f, view));
            popup = new AvKit.Popup(page, shellBody.width);
            scroll.SetContentHeight(BezelLayout.LoadoutContent(rowsPerPage, false));
            footer.Fit(BezelLayout.LoadoutContent(rowsPerPage, false));
        }

        /// <summary>LOADOUT came into view: the airframe list and the faction's liveries are read again.</summary>
        private void OnShown()
        {
            FillAirframes();
            if (airframe == null || !airframes.Contains(airframe))
                airframe = WingRequisition.Selected != null && airframes.Contains(WingRequisition.Selected) ? WingRequisition.Selected
                    : airframes.Count > 0 ? airframes[0] : null;
            liveryFor = null;
            pageKey = int.MinValue;
        }

        /// <summary>Airframes with readable hardpoints that are neither VTOL nor placeholders; offered or stored ones first.</summary>
        private void FillAirframes()
        {
            airframes.Clear();
            Encyclopedia enc = Encyclopedia.i;
            if (enc == null || enc.aircraft == null) return;
            int offered = 0;
            foreach (AircraftDefinition d in enc.aircraft)
            {
                if (d == null) continue;
                ShopAirframe a = WingRequisition.For(d, hq);
                if (a.Vtol || a.Placeholder || WingLoadoutCatalog.Layout(d) == null) continue;
                if (WingRequisition.Catalogue.Contains(d) || a.Held > 0) airframes.Insert(offered++, d);
                else airframes.Add(d);
            }
        }

        /// <summary>LOADOUT came on screen: the airframe list and the faction's liveries are read again.</summary>
        public void Shown(WmcContext c)
        {
            client = c.Client;
            ReadFaction();
            OnShown();
        }

        /// <summary>The player's faction and rank: the liveries and the mission rules the table reads.</summary>
        private void ReadFaction()
        {
            GameManager.GetLocalPlayer(out Player player);
            hq = player != null && player.HQ != null ? player.HQ
                : WingService.Instance != null && WingService.Instance.Leader != null ? WingService.Instance.Leader.NetworkHQ : null;
            mission = WingLoadoutCatalog.Mission(player != null ? player.PlayerRank : 0);
        }

        /// <summary>Which template is edited: the one last edited on this airframe, else SUPPLY's fit for it, else its first; then its
        /// keys, each set's store and the summary — only when the template, its revision or the airframe moved.</summary>
        private void Resolve()
        {
            layout = airframe != null ? WingLoadoutCatalog.Layout(airframe) : null;
            LoadoutTemplateRecord t = null;
            if (airframe != null)
            {
                string key = airframe.jsonKey;
                if (key != null && editing.TryGetValue(key, out string id)) t = Mine(WingLoadoutTemplates.ById(id));
                if (t == null) t = Mine(WingLoadoutTemplates.ById(WingRequisition.FitOf(airframe)));
                if (t == null)
                {
                    IReadOnlyList<LoadoutTemplateRecord> list = WingLoadoutTemplates.For(airframe);
                    t = list.Count > 0 ? list[0] : null;
                }
            }
            int rev = WingLoadoutTemplates.Revision;
            if (ReferenceEquals(t, current) && rev == resolvedRevision && ReferenceEquals(airframe, resolvedAirframe) && mission.Rank == resolvedRank
                && mission.TacticalOpen == resolvedTactical && mission.StrategicOpen == resolvedStrategic) return;
            current = t;
            resolvedRevision = rev;
            resolvedAirframe = airframe;
            resolvedRank = mission.Rank;
            resolvedTactical = mission.TacticalOpen;
            resolvedStrategic = mission.StrategicOpen;
            keys.Clear();
            if (current != null) keys.AddRange(current.MountKeys);
            if (layout != null) layout.Normalize(keys);
            int sets = layout != null ? layout.Sets : 0;
            if (setFacts.Length != sets) setFacts = new StoreFacts[sets];
            if (setOptions.Length != sets) setOptions = new WingLoadoutCatalog.StoreOption[sets];
            for (int s = 0; s < sets; s++)
            {
                WingLoadoutCatalog.StoreOption o = WingLoadoutCatalog.StoreOn(airframe, s, keys[s]);
                setOptions[s] = o;
                StoreFacts f = o.Facts;
                if (f.Known) f.Refused = !StoreRules.Flies(StoreRules.Check(WingLoadoutCatalog.FactsOf(o, layout.PylonsAt(s), hq), mission));
                setFacts[s] = f;
            }
            summary = layout != null ? LoadoutSummary.Of(layout, setFacts) : default;
            // What the launch's own check will empty (a store another fitted store blocks), once per change.
            if (fittedSets.Length != sets)
            {
                fittedSets = new bool[sets];
                clearedSets = new bool[sets];
            }
            for (int s = 0; s < sets; s++) fittedSets[s] = setFacts[s].Known && !setFacts[s].Refused;
            if (layout != null) layout.WillClear(fittedSets, clearedSets);
            pageKey = int.MinValue;
        }

        private LoadoutTemplateRecord Mine(LoadoutTemplateRecord t) => t != null && airframe != null && t.AirframeKey == airframe.jsonKey ? t : null;

        private WingLoadoutCatalog.StoreOption[] setOptions = new WingLoadoutCatalog.StoreOption[0];
        private bool[] fittedSets = new bool[0], clearedSets = new bool[0];

        /// <summary>The rank a nuclear store needs here (strategic or tactical).</summary>
        private int RankFor(in WingLoadoutCatalog.StoreOption o) => (int)(o.Strategic ? mission.StrategicMinRank : mission.TacticalMinRank);
        private int resolvedRevision = -1, resolvedRank = -1;
        private bool resolvedTactical, resolvedStrategic;
        private AircraftDefinition resolvedAirframe;

        public void Refresh(WmcContext c)
        {
            client = c.Client;
            // Escalation and rank move mid-mission: the rules are read every refresh (a struct, nothing allocated).
            ReadFaction();
            Resolve();
            bool asking = current != null && deleteGate.IsArmed(current.Id, Time.unscaledTime);
            int key;
            unchecked
            {
                key = (current != null ? current.Id.GetHashCode() : 1) + WingLoadoutTemplates.Revision * 31 + (airframe != null ? airframe.GetHashCode() : 0)
                    + tilePage * 7 + hpPage * 131 + (client ? 3 : 0) + (asking ? 5 : 0) + (nameField.Dirty ? 17 : 0) + airframes.Count * 1009
                    + (WingRequisition.FitOf(airframe) != null ? WingRequisition.FitOf(airframe).GetHashCode() : 0) + mission.Rank * 13 + WingPilotRoster.Version * 37
                    + (mission.TacticalOpen ? 19 : 0) + (mission.StrategicOpen ? 23 : 0);
            }
            nameField.EditingId = current?.Id;
            if (key == pageKey && ReferenceEquals(liveryFaction, hq != null ? hq.faction : null)) return;
            pageKey = key;
            RefreshCard(asking);
            RefreshTiles();
            RefreshTemplateBar(asking);
            RefreshHardpoints();
            RefreshLivery();
            string code = airframe != null ? SupplyWords.Code(airframe.code, airframe.unitName) : null;
            hint = LoadoutWords.Hint(client, airframe != null, current != null, code);
            alert = asking ? LoadoutWords.DeleteAsk(current.Name) : current != null ? LoadoutWords.EmptyHereAlert(summary.Refused + summary.Blocked) : null;
        }

        // ---------------------------------------------------------------- the build card

        private Image cardRail, cardIcon, chipRail;
        private TMP_Text titleText, chipText, chainText;
        private WmcNameField nameField;

        private void BuildCard(RectTransform r)
        {
            AvStyled.Box(r, new Rect(0f, 0f, width, BezelLayout.CardH), "card");
            cardRail = AvStyled.Rail(r, new Rect(0f, 0f, 3f, BezelLayout.CardH), "inert");
            cardIcon = AvKit.Panel(r, new Rect(10f, -10f, 40f, 28f), Color.white);
            cardIcon.preserveAspect = true;
            cardIcon.raycastTarget = false;
            cardIcon.enabled = false;
            titleText = WmcKit.Text(r, new Rect(58f, -6f, 304f, 18f), "row-name");
            var chip = new Rect(368f, -6f, 84f, 16f);
            AvStyled.Box(r, chip, "chip");
            chipRail = AvStyled.Rail(r, new Rect(chip.x, chip.y, 3f, chip.height), "inert");
            chipText = WmcKit.Text(r, new Rect(chip.x + 7f, chip.y, chip.width - 9f, chip.height), "row-sub");
            chainText = WmcKit.Text(r, new Rect(58f, -26f, width - 64f, 14f), "row-sub");
            AvStyled.Label(r, new Rect(10f, -50f, 40f, 26f), "NAME", "metric-key");
            nameField = WmcNameField.Build(r, new Rect(54f, -50f, 244f, 26f), TemplateNames.MaxChars, CommitName,
                "The template's name as SUPPLY's FIT lists it: Enter saves it (16 characters at most).");
            WmcKit.Text(r, new Rect(306f, -50f, width - 312f, 26f), "row-sub").text = "PRESET · SUPPLY FIT";
        }

        private void RefreshCard(bool asking)
        {
            string code = airframe != null ? SupplyWords.Code(airframe.code, airframe.unitName) : WmcText.Unknown;
            bool supplyFit = current != null && WingRequisition.FitOf(airframe) == current.Id;
            WmcKit.Set(titleText, airframe != null ? LoadoutWords.Title(code, current?.Name) : "NO AIRFRAME");
            string state;
            WmcKit.Set(chipText, LoadoutWords.Chip(current != null, nameField.Dirty, supplyFit, out state));
            WmcUi.SetRail(chipRail, state);
            WmcUi.SetRail(cardRail, asking ? "warn" : state);
            WmcKit.Set(chainText, airframe != null ? LoadoutWords.Build(summary, current != null, summary.Refused) : "Pick an airframe below");
            cardIcon.sprite = airframe != null ? IconFactory.Aircraft(airframe) : null;
            cardIcon.enabled = cardIcon.sprite != null;
            nameField.SetText(current?.Name ?? "");
            nameField.SetInteractable(current != null);
        }

        private void CommitName(string id, string typed)
        {
            LoadoutTemplateRecord t = WingLoadoutTemplates.ById(id);
            if (t != null && WingLoadoutTemplates.Rename(t, typed)) WingToast.Show("Template renamed " + t.Name);
            WmcPanel.Instance?.Refresh();
        }

        // ---------------------------------------------------------------- the pinned LIVERY row

        private TMP_Text liveryKey, liveryLabel, targetLabel;
        private AvButton[] targetStepper;
        private readonly List<WingPilot> targets = new List<WingPilot>();
        private WingPilot liveryPilot;
        private AvButton[] liveryStepper;
        private readonly List<WingLoadoutTemplates.LiveryOption> liveries = new List<WingLoadoutTemplates.LiveryOption>();
        private readonly List<string> liveryTokens = new List<string>();
        private AircraftDefinition liveryFor;
        private RectTransform liveryRoot;
        private WmcFooter footer;
        private Faction liveryFaction;

        private void BuildLivery(float top)
        {
            // Its own container, docked under the table (WmcFooter).
            var go = new GameObject("LoadoutLivery", typeof(RectTransform));
            liveryRoot = (RectTransform)go.transform;
            liveryRoot.SetParent(page, false);
            AvKit.Place(liveryRoot, new Rect(0f, top, 1f, BezelLayout.LiveryPin));
            float y = -(BezelLayout.LiveryPin - BezelLayout.LiveryRow);
            liveryKey = WmcKit.Text(liveryRoot, new Rect(body.x, y, 112f, BezelLayout.LiveryRow), "metric-key");
            targetStepper = AvKit.Stepper(liveryRoot, body.x + 116f, y, 210f, out targetLabel,
                () => StepTarget(-1), () => StepTarget(1), "Choose the airframe default or a pilot. This does not change the next launch.");
            ids["lo.pilot.prev"] = targetStepper[0];
            ids["lo.pilot.next"] = targetStepper[1];
            liveryStepper = AvKit.Stepper(liveryRoot, body.x + 332f, y, width - 332f, out liveryLabel, () => StepLivery(-1), () => StepLivery(1),
                "The livery this airframe's wingmen wear (STANDARD: the faction's own).");
            ids["lo.livery.prev"] = liveryStepper[0];
            ids["lo.livery.next"] = liveryStepper[1];
        }

        private void RefreshLivery()
        {
            Faction faction = hq != null ? hq.faction : null;
            WingPilotRoster.Roster(targets);
            if (client) targets.Clear();
            targets.RemoveAll(p => p.Lost || string.IsNullOrWhiteSpace(p.Callsign));
            if (!targets.Contains(liveryPilot)) liveryPilot = null;
            WmcKit.Set(targetLabel, liveryPilot == null ? "ALL PILOTS" : WmcText.Cut(liveryPilot.Callsign, 16));
            foreach (AvButton b in targetStepper)
            {
                b.SetEnabled(targets.Count > 0);
                b.WithTooltip(client ? "The host manages pilot liveries." : targets.Count == 0 ? "Recruit a pilot on WING first."
                    : "Choose a pilot or edit the shared default. This does not change the next launch.");
            }
            if (liveries.Count == 0 || !ReferenceEquals(liveryFor, airframe) || !ReferenceEquals(liveryFaction, faction))
            {
                liveryFor = airframe;
                liveryFaction = faction;
                WingLoadoutTemplates.Liveries(airframe, faction, liveries);
                liveryTokens.Clear();
                foreach (WingLoadoutTemplates.LiveryOption o in liveries) liveryTokens.Add(o.Token);
            }
            string code = airframe != null ? SupplyWords.Code(airframe.code, airframe.unitName) : WmcText.Unknown;
            WmcKit.Set(liveryKey, LoadoutWords.LiveryKey(code));
            string saved = WingLoadoutTemplates.LiveryTokenOf(airframe, liveryPilot);
            int i = LiveryChoice.IndexOf(liveryTokens, saved);
            bool unavailable = saved != null && i == 0;
            string label = liveries[i].Label;
            if (liveryPilot != null && i == 0)
            {
                int shared = LiveryChoice.IndexOf(liveryTokens, WingLoadoutTemplates.LiveryTokenOf(airframe));
                label = "DEFAULT - " + liveries[shared].Label;
            }
            WmcKit.Set(liveryLabel, unavailable ? "UNAVAILABLE - " + label : label);
            bool can = airframe != null && (liveries.Count > 1 || unavailable);
            foreach (AvButton b in liveryStepper)
            {
                b.SetEnabled(can);
                b.WithTooltip(unavailable ? "This skin is unavailable. Either arrow clears the saved choice." : can ? (liveryPilot == null ? "Shared default for this airframe. Individual choices take priority."
                    : "Livery for " + liveryPilot.Callsign + " on this airframe. DEFAULT follows ALL PILOTS.")
                    : airframe == null ? "Pick an airframe first." : "This faction offers no other livery for it.");
            }
        }

        private void StepTarget(int dir)
        {
            RefreshLivery();
            int next = LiveryChoice.Step(targets.IndexOf(liveryPilot) + 1, targets.Count + 1, dir);
            liveryPilot = next == 0 ? null : targets[next - 1];
            RefreshLivery();
        }

        private void SaveLivery(string token)
        {
            WingLoadoutTemplates.SetLivery(airframe, token, liveryPilot);
            WingService wing = WingService.Instance;
            if (client || wing == null) return;
            foreach (WingMember m in wing.Members)
            {
                if (m.Released || m.Aircraft == null || m.Aircraft.definition != airframe) continue;
                WingPilot pilot = WingPilotRoster.Of(m);
                if (pilot == null || (liveryPilot != null && pilot != liveryPilot)) continue;
                if (liveryPilot == null && LiveryChoice.IndexOf(liveryTokens, WingLoadoutTemplates.LiveryTokenOf(airframe, pilot)) > 0) continue;
                WingLoadoutTemplates.ApplyLivery(m.Aircraft, pilot, editing: true);
            }
        }

        private void StepLivery(int dir)
        {
            if (airframe == null || liveries.Count == 0) return;
            string saved = WingLoadoutTemplates.LiveryTokenOf(airframe, liveryPilot);
            int i = LiveryChoice.IndexOf(liveryTokens, saved);
            SaveLivery(saved != null && i == 0 ? null : liveryTokens[LiveryChoice.Step(i, liveries.Count, dir)]);
            WmcPanel.Instance?.Refresh();
        }
    }
}
