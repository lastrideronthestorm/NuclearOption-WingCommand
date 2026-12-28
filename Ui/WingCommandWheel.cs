using System;
using System.Globalization;
using BepInEx.Configuration;
using HarmonyLib;
using NOAvionics.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Harmony calls postfixes by reflection.
#pragma warning disable IDE0051

namespace WingCommand
{
    /// <summary>Vanilla-matched 5-command wingman radial wheel (FORM UP · ATTACK TARGET · ENGAGE · ORBIT HERE · RTB),
    /// hosted alongside <c>RadialMenuMain</c> with vanilla R/L/U/Down navigation, POV HAT, optional stick X/Y, mouse pointer,
    /// 1–5 quick keys, and persistent keyboard/flight-stick open bindings.</summary>
    internal sealed class WingCommandWheel : IWingService
    {
        private const float DefaultWheelDiameter = 268f;
        private const float FlashSeconds = 0.18f;
        private const float SectorFill = 1f / CommandWheelModel.SliceCount;

        private static readonly KeyCode[] CaptureKeys =
        {
            KeyCode.BackQuote, KeyCode.Tab, KeyCode.Space, KeyCode.Return, KeyCode.Backspace,
            KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Backslash,
            KeyCode.Semicolon, KeyCode.Quote, KeyCode.Comma, KeyCode.Period, KeyCode.Slash,
            KeyCode.CapsLock, KeyCode.ScrollLock, KeyCode.Insert, KeyCode.Delete, KeyCode.Home, KeyCode.End,
            KeyCode.PageUp, KeyCode.PageDown,
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F, KeyCode.G, KeyCode.H, KeyCode.I,
            KeyCode.J, KeyCode.K, KeyCode.L, KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P, KeyCode.Q, KeyCode.R,
            KeyCode.S, KeyCode.T, KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X, KeyCode.Y, KeyCode.Z,
            KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
            KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
            KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4,
            KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9,
            KeyCode.KeypadPeriod, KeyCode.KeypadDivide, KeyCode.KeypadMultiply, KeyCode.KeypadMinus,
            KeyCode.KeypadPlus, KeyCode.KeypadEnter, KeyCode.KeypadEquals,
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6, KeyCode.F7, KeyCode.F8,
            KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12, KeyCode.F13, KeyCode.F14, KeyCode.F15,
            KeyCode.Mouse2, KeyCode.Mouse3, KeyCode.Mouse4, KeyCode.Mouse5, KeyCode.Mouse6,
        };

        public string Name => "CommandWheel";

        public static bool IsOpen { get; private set; }
        public static bool CapturingStick { get; private set; }
        public static bool CapturingKey { get; private set; }

        private static float captureReadyAt;
        private static string captureStatus = "Click to bind a flight stick / HOTAS button.";

        private static GameObject canvasGo;
        private static GameObject wheelHostGo;
        private static bool builtWithVanilla;
        private static float wheelDiameter = DefaultWheelDiameter;
        private static CanvasGroup canvasGroup;
        private static RectTransform wheelRoot;
        private static Image hubFill, outerRim;
        private static TMP_Text hubTitle, hubSubtitle;
        private static readonly Image[] wedges = new Image[CommandWheelModel.SliceCount];
        private static readonly Image[] icons = new Image[CommandWheelModel.SliceCount];
        private static readonly TMP_Text[] labels = new TMP_Text[CommandWheelModel.SliceCount];
        private static Sprite proceduralRing, proceduralOuterBorder, proceduralDisc;
        private static readonly WheelMemberInfo[] wheelMembersScratch = new WheelMemberInfo[FormationCatalog.MaxSlots];
        private static bool built;

        private HotasBinding stickBinding;
        private bool stickBound;
        private string parsedStickRaw;

        private int hovered = -1;
        private int flashed = -1;
        private float flashUntil = -1f;
        private float virtualX, virtualY;
        private bool selectionSticky;
        private bool mouseArmed;
        private Vector3 openMousePos;
        private Vector3 lastMousePos;
        private bool openedByHold;
        private bool openedByStick;

        // Default vanilla Image 1 palette (dark translucent charcoal ring + deep crimson active slice + warm caution slice)
        private Color sectorInactive = new Color(0.05f, 0.06f, 0.07f, 0.74f);
        private Color sectorActive = new Color(0.54f, 0.10f, 0.09f, 0.86f);
        private Color sectorCautionActive = new Color(0.68f, 0.22f, 0.08f, 0.88f);

        public static void BeginStickCapture()
        {
            CapturingKey = false;
            CapturingStick = true;
            captureReadyAt = Time.unscaledTime + 0.25f;
            captureStatus = "Press any flight stick button (Esc cancels)...";
            WingToast.Show("Press any flight stick / HOTAS button to bind Command Wheel (Esc cancels)");
        }

        public static void CancelStickCapture()
        {
            if (!CapturingStick) return;
            CapturingStick = false;
            captureStatus = "Binding cancelled.";
            WingToast.Show("Command wheel stick binding cancelled");
        }

        public static void BeginKeyCapture()
        {
            CapturingStick = false;
            CapturingKey = true;
            captureReadyAt = Time.unscaledTime + 0.25f;
            WingToast.Show("Press any key to bind Command Wheel (Esc cancels)");
        }

        public static void CancelKeyCapture()
        {
            if (!CapturingKey) return;
            CapturingKey = false;
            WingToast.Show("Command wheel key binding cancelled");
        }

        /// <summary>Driven once per frame from <see cref="WingRuntime.Update"/> so bindings capture both on the Main Menu
        /// and in-mission without duplicating work in <see cref="Tick"/>.</summary>
        public static void TickGlobalCapture()
        {
            if (!CapturingStick && !CapturingKey) return;
            WingConfig cfg = Plugin.Settings;
            if (cfg == null)
            {
                CapturingStick = false;
                CapturingKey = false;
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (CapturingStick) CancelStickCapture();
                else CancelKeyCapture();
                return;
            }

            if (Time.unscaledTime < captureReadyAt) return;

            if (CapturingStick)
            {
                if (!Rewired.ReInput.isReady || Rewired.ReInput.controllers == null) return;
                var joysticks = Rewired.ReInput.controllers.Joysticks;
                if (joysticks == null) return;

                for (int j = 0; j < joysticks.Count; j++)
                {
                    Rewired.Joystick stick = joysticks[j];
                    if (stick == null) continue;
                    // Rising-edge only so latched toggle switches on HOTAS throttles do not self-trigger.
                    for (int b = 0; b < stick.buttonCount; b++)
                    {
                        if (!stick.GetButtonDown(b)) continue;
                        string formatted = CommandWheelModel.FormatHotasCapture(stick.name, b + 1);
                        cfg.HotasCommandWheel.Value = formatted;
                        cfg.SaveWheelBindings();
                        CapturingStick = false;
                        captureStatus = "Bound to: " + formatted;
                        Plugin.Logger?.LogInfo("[CommandWheel] stick binding saved: " + formatted);
                        WingToast.Show("Command Wheel bound to " + formatted);
                        return;
                    }
                }
                return;
            }

            for (int i = 0; i < CaptureKeys.Length; i++)
            {
                KeyCode kc = CaptureKeys[i];
                if (!Input.GetKeyDown(kc)) continue;
                cfg.KeyCommandWheel.Value = new KeyboardShortcut(kc);
                cfg.SaveWheelBindings();
                CapturingKey = false;
                Plugin.Logger?.LogInfo("[CommandWheel] key binding saved: " + kc);
                WingToast.Show("Command Wheel key bound to " + kc);
                return;
            }
        }

        /// <summary>BepInEx ConfigurationManager button drawer for one-click flight stick binding.</summary>
        internal static void DrawConfigBindButton(ConfigEntryBase entry)
        {
            GUILayout.BeginVertical();
            string cur = Plugin.Settings?.HotasCommandWheel?.Value;
            string btnLabel = CapturingStick ? "Cancel capture (press stick btn...)" : "Bind flight stick button";
            if (GUILayout.Button(btnLabel))
            {
                if (CapturingStick) CancelStickCapture();
                else BeginStickCapture();
            }
            string info = CapturingStick ? captureStatus
                : string.IsNullOrWhiteSpace(cur) ? "Unbound. " + captureStatus
                : "Bound to: " + cur;
            GUILayout.Label(info, new GUIStyle(GUI.skin.label) { wordWrap = true });
            GUILayout.EndVertical();
        }

        public void Activate()
        {
            IsOpen = false;
            hovered = -1;
            flashed = -1;
            selectionSticky = false;
            mouseArmed = false;
            parsedStickRaw = null;
        }

        public void Deactivate()
        {
            IsOpen = false;
            PauseKeyHold.Set(KeyHold.Wheel, false, now: true);
            DestroyUi();
        }

        public void FixedTick(float dt)
        {
        }

        public void Tick(float dt)
        {
            WingConfig cfg = Plugin.Settings;
            if (cfg == null) return;

            ParseStickBinding(cfg.HotasCommandWheel.Value);

            if (CapturingStick || CapturingKey)
            {
                UpdateFade(dt);
                return;
            }

            if (WmcNameField.Typing)
            {
                if (IsOpen) Close(confirm: false);
                UpdateFade(dt);
                return;
            }

            bool keyDown = cfg.KeyCommandWheel.Value.MainKey != KeyCode.None && cfg.KeyCommandWheel.Value.IsDown();
            bool keyHeld = cfg.KeyCommandWheel.Value.MainKey != KeyCode.None && cfg.KeyCommandWheel.Value.IsPressed();
            bool keyUp = cfg.KeyCommandWheel.Value.MainKey != KeyCode.None && cfg.KeyCommandWheel.Value.IsUp();
            bool stickDown = PollStickTrigger(down: true, held: false, up: false);
            bool stickHeld = PollStickTrigger(down: false, held: true, up: false);
            bool stickUp = PollStickTrigger(down: false, held: false, up: true);

            bool holdMode = cfg.WheelHoldToOpen.Value;

            if (!IsOpen)
            {
                if ((keyDown || stickDown) && CanOpen())
                {
                    openedByHold = holdMode;
                    openedByStick = stickDown && !keyDown;
                    Open();
                }
                UpdateFade(dt);
                return;
            }

            // Close cleanly if mission ended or game paused.
            if (Time.timeScale <= 0f || WingService.Instance == null)
            {
                Close(confirm: false);
                UpdateFade(dt);
                return;
            }

            // Number keys 1-5 trigger immediately and close.
            for (int i = 0; i < CommandWheelModel.SliceCount; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    Execute(i);
                    Close(confirm: false);
                    UpdateFade(dt);
                    return;
                }
            }

            // Right-click or Esc cancels cleanly.
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                Close(confirm: false);
                UpdateFade(dt);
                return;
            }

            UpdateSelection(cfg.WheelStickSelect.Value);
            UpdateVisuals();

            if (openedByHold)
            {
                bool released = openedByStick ? (stickUp || !stickHeld) : (keyUp || !keyHeld);
                if (released || Input.GetMouseButtonDown(0))
                    Close(confirm: true);
            }
            else
            {
                if (keyDown || stickDown || Input.GetMouseButtonDown(0))
                    Close(confirm: true);
            }

            UpdateFade(dt);
        }

        private void ParseStickBinding(string raw)
        {
            if (ReferenceEquals(raw, parsedStickRaw) || raw == parsedStickRaw) return;
            parsedStickRaw = raw;
            stickBound = HotasBinding.TryParse(raw, out stickBinding);
            if (!stickBound && !HotasBinding.IsUnbound(raw))
                Plugin.Logger.LogWarning($"[CommandWheel] Hotas/CommandWheel = \"{raw}\" is not <device>:<button>; ignored");
        }

        private bool PollStickTrigger(bool down, bool held, bool up)
        {
            if (!stickBound) return false;
            if (!Rewired.ReInput.isReady || Rewired.ReInput.controllers == null) return false;
            var joysticks = Rewired.ReInput.controllers.Joysticks;
            if (joysticks == null || joysticks.Count == 0) return false;

            for (int j = 0; j < joysticks.Count; j++)
            {
                Rewired.Joystick stick = joysticks[j];
                if (stick == null || stickBinding.Button > stick.buttonCount) continue;
                if (!stickBinding.Matches(stick.name) && !stickBinding.Matches(stick.hardwareName)) continue;
                int idx = stickBinding.Button - 1;
                if (down && stick.GetButtonDown(idx)) return true;
                if (held && stick.GetButton(idx)) return true;
                if (up && stick.GetButtonUp(idx)) return true;
            }
            return false;
        }

        private static bool CanOpen()
        {
            if (Time.timeScale <= 0f) return false;
            if (WingService.Instance == null) return false;
            // NEVER check RadialMenuMain.IsInUse() while IsOpen is true (our postfix returns true).
            try { if (RadialMenuMain.IsInUse()) return false; }
            catch { }
            return GameManager.GetLocalAircraft(out Aircraft local) && local != null;
        }

        private void Open()
        {
            RadialMenuMain rm = SceneSingleton<RadialMenuMain>.i;
            GameObject menuObj = GameAccess.GetMenuObject(rm);
            if (!built || canvasGo == null || wheelHostGo == null || (!builtWithVanilla && menuObj != null))
                EnsureBuilt();

            if (canvasGo != null && !canvasGo.activeSelf)
            {
                canvasGo.SetActive(true);
                Canvas.ForceUpdateCanvases();
            }
            SyncCanvasAndPositionFromVanilla(menuObj);

            SampleVanillaColors();
            IsOpen = true;
            hovered = -1;
            virtualX = 0f;
            virtualY = 0f;
            selectionSticky = false;
            mouseArmed = false;
            openMousePos = Input.mousePosition;
            lastMousePos = openMousePos;
            PauseKeyHold.Set(KeyHold.Wheel, true);
            if (wheelHostGo != null && !wheelHostGo.activeSelf) wheelHostGo.SetActive(true);
            UpdateVisuals();
        }

        private void Close(bool confirm)
        {
            int target = hovered;
            IsOpen = false;
            hovered = -1;
            selectionSticky = false;
            mouseArmed = false;
            PauseKeyHold.Set(KeyHold.Wheel, false);
            if (confirm && target >= 0 && target < CommandWheelModel.SliceCount)
                Execute(target);
        }

        private void MarkNonMouseSelected()
        {
            selectionSticky = true;
            mouseArmed = false;
            openMousePos = Input.mousePosition;
            lastMousePos = openMousePos;
            virtualX = 0f;
            virtualY = 0f;
        }

        private void UpdateSelection(WheelStickInput mode)
        {
            int next = hovered;
            Rewired.Player p = GetRewiredPlayer();
            int radialMode = PlayerSettings.radialControl;

            // 1. Vanilla Nuclear Option "Radial Menu" R/L/U/Down bindings (exact polarity per PlayerSettings.radialControl).
            if (p != null)
            {
                if (radialMode != 0)
                {
                    bool rDown = false, lDown = false, uDown = false, dDown = false;
                    try
                    {
                        rDown = p.GetButtonDown("Radial Menu Horizontal");
                        lDown = p.GetNegativeButtonDown("Radial Menu Horizontal");
                        uDown = p.GetButtonDown("Radial Menu Vertical");
                        dDown = p.GetNegativeButtonDown("Radial Menu Vertical");
                    }
                    catch { }
                    if (rDown || lDown || uDown || dDown)
                    {
                        next = CommandWheelModel.StepDirectional(hovered, rDown, lDown, uDown, dDown);
                        MarkNonMouseSelected();
                        ApplyHover(next);
                        return;
                    }
                }
                else
                {
                    float rx = 0f, ry = 0f;
                    try
                    {
                        rx = p.GetAxis("Radial Menu Horizontal");
                        ry = -p.GetAxis("Radial Menu Vertical");
                    }
                    catch { }
                    if (rx * rx + ry * ry > 0.10f)
                    {
                        next = CommandWheelModel.ResolveAnalogSector(rx, ry, hovered, 0.32f);
                        MarkNonMouseSelected();
                        ApplyHover(next);
                        return;
                    }
                }
            }

            // 2. Physical POV HAT switch (skip only while a vanilla radial button is actively held so we don't fight it).
            if (!AnyVanillaRadialButton(p) && TryReadHat(out float hx, out float hy))
            {
                next = CommandWheelModel.ResolveAnalogSector(hx, hy, hovered, 0.25f);
                MarkNonMouseSelected();
                ApplyHover(next);
                return;
            }

            // 3. Optional main flight stick X/Y deflection.
            if (mode == WheelStickInput.StickAxis && TryReadStickAxes(out float sx, out float sy))
            {
                next = CommandWheelModel.ResolveAnalogSector(sx, sy, hovered, 0.38f);
                MarkNonMouseSelected();
                ApplyHover(next);
                return;
            }

            // 4. Mouse pointer (only once moved past threshold) or accumulated look delta (hidden/locked cockpit view).
            if (mode != WheelStickInput.HatOnly)
            {
                bool visiblePointer = Cursor.visible && Cursor.lockState != CursorLockMode.Locked;
                if (visiblePointer)
                {
                    Vector3 curMouse = Input.mousePosition;
                    Vector2 center = GetWheelScreenCenter();
                    next = CommandWheelModel.StepVisibleMouse(curMouse.x, curMouse.y,
                        openMousePos.x, openMousePos.y, center.x, center.y, hovered,
                        ref mouseArmed, ref selectionSticky);
                    lastMousePos = curMouse;
                }
                else
                {
                    float mx = 0f, my = 0f;
                    try
                    {
                        if (p != null)
                        {
                            mx = p.GetAxis("Pan View");
                            my = -p.GetAxis("Tilt View");
                        }
                    }
                    catch { }
                    if (Mathf.Abs(mx) < 0.001f && Mathf.Abs(my) < 0.001f)
                    {
                        mx = Input.GetAxisRaw("Mouse X");
                        my = Input.GetAxisRaw("Mouse Y");
                    }
                    Vector3 curMouse = Input.mousePosition;
                    if (Mathf.Abs(mx) < 0.001f && Mathf.Abs(my) < 0.001f && Cursor.lockState != CursorLockMode.Locked)
                    {
                        mx = (curMouse.x - lastMousePos.x) * 0.25f;
                        my = (curMouse.y - lastMousePos.y) * 0.25f;
                    }
                    lastMousePos = curMouse;
                    next = CommandWheelModel.StepCockpitMouseDelta(mx, my, hovered,
                        ref virtualX, ref virtualY, ref mouseArmed, ref selectionSticky);
                }
            }

            ApplyHover(next);
        }

        private void ApplyHover(int next)
        {
            if (next == hovered) return;
            hovered = next;
            if (hovered >= 0) AvUiSound.Play(AvUiCue.Hover);
        }

        private static Rewired.Player GetRewiredPlayer()
        {
            if (GameManager.playerInput != null) return GameManager.playerInput;
            if (Rewired.ReInput.isReady && Rewired.ReInput.players != null)
                return Rewired.ReInput.players.GetPlayer(0);
            return null;
        }

        private static bool AnyVanillaRadialButton(Rewired.Player p)
        {
            if (p == null) return false;
            try
            {
                return p.GetButton("Radial Menu Horizontal")
                    || p.GetNegativeButton("Radial Menu Horizontal")
                    || p.GetButton("Radial Menu Vertical")
                    || p.GetNegativeButton("Radial Menu Vertical");
            }
            catch
            {
                return false;
            }
        }

        private static Vector2 GetWheelScreenCenter()
        {
            if (wheelRoot == null) return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Canvas parentCanvas = wheelRoot.GetComponentInParent<Canvas>();
            Camera cam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? parentCanvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(cam, wheelRoot.position);
        }

        private bool TryReadHat(out float x, out float y)
        {
            x = 0f;
            y = 0f;
            if (!Rewired.ReInput.isReady || Rewired.ReInput.controllers == null) return false;
            var joysticks = Rewired.ReInput.controllers.Joysticks;
            if (joysticks == null) return false;

            // Check matching bound stick first, then any connected stick with a HAT.
            for (int pass = 0; pass < 2; pass++)
            {
                for (int j = 0; j < joysticks.Count; j++)
                {
                    Rewired.Joystick stick = joysticks[j];
                    if (stick == null || stick.hatCount == 0) continue;
                    bool matches = stickBound && (stickBinding.Matches(stick.name) || stickBinding.Matches(stick.hardwareName));
                    if ((pass == 0) != matches) continue;
                    for (int h = 0; h < stick.hatCount; h++)
                    {
                        var hat = stick.Hats[h];
                        if (hat == null) continue;
                        if (CommandWheelModel.ResolveHatVector(
                                hat.buttonUp?.value == true,
                                hat.buttonRight?.value == true,
                                hat.buttonDown?.value == true,
                                hat.buttonLeft?.value == true,
                                hat.buttonUpRight?.value == true,
                                hat.buttonDownRight?.value == true,
                                hat.buttonDownLeft?.value == true,
                                hat.buttonUpLeft?.value == true,
                                out x, out y))
                            return true;
                    }
                }
            }
            return false;
        }

        private bool TryReadStickAxes(out float x, out float y)
        {
            x = 0f;
            y = 0f;
            if (!Rewired.ReInput.isReady || Rewired.ReInput.controllers == null) return false;
            var joysticks = Rewired.ReInput.controllers.Joysticks;
            if (joysticks == null) return false;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int j = 0; j < joysticks.Count; j++)
                {
                    Rewired.Joystick stick = joysticks[j];
                    if (stick == null || stick.axisCount < 2) continue;
                    bool matches = stickBound && (stickBinding.Matches(stick.name) || stickBinding.Matches(stick.hardwareName));
                    if ((pass == 0) != matches) continue;
                    float ax = stick.GetAxis(0);
                    float ay = -stick.GetAxis(1);
                    if (ax * ax + ay * ay >= 0.38f * 0.38f)
                    {
                        x = ax;
                        y = ay;
                        return true;
                    }
                }
            }
            return false;
        }

        private void Execute(int index)
        {
            WheelScopeResult target = ResolveWheelScope(WingService.Instance, buildScope: true);
            if (!target.HasTarget)
            {
                AvUiSound.Play(AvUiCue.Caution);
                WingToast.Show(target.AwacsOnly ? "AWACS stays on station — command it from WMC" : "No wingmen in the wing");
                return;
            }

            flashed = index;
            flashUntil = Time.unscaledTime + FlashSeconds;
            AvUiSound.Play(AvUiCue.Confirm);

            WingScope scope = target.Scope;
            switch (CommandWheelModel.Slices[index].Order)
            {
                case BasicWingOrder.FormUp: WingCommands.FormUp(scope); break;
                case BasicWingOrder.AttackTarget: WingCommands.AttackTarget(scope); break;
                case BasicWingOrder.Engage: WingCommands.Engage(scope); break;
                case BasicWingOrder.OrbitHere: WingCommands.OrbitHere(scope); break;
                case BasicWingOrder.Rtb: WingCommands.Rtb(scope); break;
            }
        }

        private static WheelScopeResult ResolveWheelScope(WingService wing, bool buildScope)
        {
            if (wing == null) return default;
            WmcPanel panel = WmcPanel.Instance;
            WingScope raw = DynamicMap.mapMaximized && panel != null && panel.Visible && panel.Context.Selection.Count > 0
                ? panel.Context.Scope
                : WingScope.Wing;

            int n = 0;
            for (int i = 0; i < wing.Members.Count && n < wheelMembersScratch.Length; i++)
            {
                WingMember m = wing.Members[i];
                if (m.Released || !m.Alive || (object)m.Aircraft == null) continue;
                uint id = m.Aircraft.persistentID.Id;
                int elem = wing.ElementOf(m);
                bool inRaw = raw.Kind == ScopeKind.Wing
                    || (raw.Kind == ScopeKind.Element
                        ? elem == raw.Element
                        : raw.Members != null && Array.IndexOf(raw.Members, id) >= 0);
                wheelMembersScratch[n++] = new WheelMemberInfo
                {
                    Id = id,
                    Element = elem,
                    IsAwacs = wing.IsAwacs(m),
                    InRawScope = inRaw,
                };
            }
            return CommandWheelModel.ResolveWheelScope(wheelMembersScratch, n, buildScope);
        }

        private void UpdateFade(float dt)
        {
            if (canvasGroup == null || wheelHostGo == null) return;
            float target = IsOpen ? 1f : 0f;
            float speed = IsOpen ? 12f : 6f;
            if (Mathf.Abs(canvasGroup.alpha - target) > 0.005f)
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, target, speed * Mathf.Max(0.001f, dt));
            else
                canvasGroup.alpha = target;

            bool show = IsOpen || canvasGroup.alpha > 0.01f;
            if (wheelHostGo.activeSelf != show) wheelHostGo.SetActive(show);
            if (canvasGo != null && canvasGo.activeSelf != show) canvasGo.SetActive(show);
        }

        private void UpdateVisuals()
        {
            if (!built) return;
            bool hasTarget = TryGetLockedEnemyName(out string targetName);
            WheelScopeResult target = ResolveWheelScope(WingService.Instance, buildScope: false);
            int count = target.Count;
            bool awacsOnly = target.AwacsOnly;

            Color idleIcon = new Color(0.84f, 0.88f, 0.90f, 0.88f);
            Color warmActive = new Color(1.0f, 0.92f, 0.72f, 1.0f);
            Color flashFill = Color.Lerp(sectorActive, Color.white, 0.55f).WithAlpha(0.92f);

            for (int i = 0; i < CommandWheelModel.SliceCount; i++)
            {
                WheelSlice s = CommandWheelModel.Slices[i];
                bool active = i == hovered;
                bool isFlash = i == flashed && Time.unscaledTime < flashUntil;
                bool unavailable = (count == 0) || (s.RequiresTarget && !hasTarget);

                Color wedgeCol = isFlash ? flashFill
                    : active ? (s.Caution ? sectorCautionActive : sectorActive)
                    : sectorInactive;
                wedges[i].color = wedgeCol;

                Color fg = unavailable && !active ? idleIcon.WithAlpha(0.38f)
                    : active ? (s.Caution ? warmActive : Color.white)
                    : idleIcon;
                icons[i].color = fg;
                labels[i].color = active ? fg : fg.WithAlpha(unavailable ? 0.34f : 0.78f);
            }

            if (outerRim != null)
                outerRim.color = new Color(0.86f, 0.90f, 0.92f, 0.52f);

            if (hubFill != null)
                hubFill.color = new Color(0.04f, 0.05f, 0.06f, 0.90f);

            if (hubTitle != null)
            {
                string sq = Plugin.Settings?.SquadronName?.Value;
                hubTitle.text = hovered < 0 && string.IsNullOrWhiteSpace(sq)
                    ? "WING"
                    : CommandWheelModel.FormatCenterTitle(hovered, sq);
                hubTitle.color = hovered >= 0 && CommandWheelModel.Slices[hovered].Caution
                    ? warmActive : Color.white;
            }
            if (hubSubtitle != null)
            {
                hubSubtitle.text = CommandWheelModel.FormatCompactSubtitle(hovered, count, hasTarget, targetName, awacsOnly);
                hubSubtitle.color = new Color(0.70f, 0.75f, 0.78f, 0.85f);
            }
        }

        private static bool TryGetLockedEnemyName(out string name)
        {
            name = null;
            if (!GameManager.GetLocalAircraft(out Aircraft local) || local == null || local.weaponManager == null) return false;
            var targets = local.weaponManager.GetTargetList();
            if (targets == null) return false;
            foreach (Unit u in targets)
            {
                if (u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != local.NetworkHQ)
                {
                    name = u.unitName;
                    return true;
                }
            }
            return false;
        }

        private void SampleVanillaColors()
        {
            sectorInactive = new Color(0.05f, 0.06f, 0.07f, 0.74f);
            sectorActive = new Color(0.54f, 0.10f, 0.09f, 0.86f);
            sectorCautionActive = new Color(0.68f, 0.22f, 0.08f, 0.88f);

            RadialMenuMain rm = SceneSingleton<RadialMenuMain>.i;
            if (rm == null) return;
            RadialMenuAction[] acts = GameAccess.GetActionsMain(rm);
            if (acts == null) return;
            bool gotInactive = false, gotActive = false, gotCaution = false;
            for (int i = 0; i < acts.Length; i++)
            {
                if (acts[i] == null) continue;
                if (!GameAccess.TryGetActionColors(acts[i], out Color inact, out Color act, out bool caution)) continue;
                if (!caution)
                {
                    if (!gotInactive && Mathf.Max(inact.r, inact.g, inact.b) < 0.25f && inact.a >= 0.45f)
                    {
                        sectorInactive = inact;
                        gotInactive = true;
                    }
                    if (!gotActive && act.a > 0.25f)
                    {
                        sectorActive = act;
                        gotActive = true;
                    }
                }
                else if (!gotCaution && act.a > 0.25f)
                {
                    sectorCautionActive = act;
                    gotCaution = true;
                }
            }
        }

        private static void SyncCanvasAndPositionFromVanilla(GameObject menuObj)
        {
            if (canvasGo == null || wheelRoot == null) return;
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            CanvasScaler ours = canvasGo.GetComponent<CanvasScaler>();
            Canvas vanillaCanvas = menuObj != null ? menuObj.GetComponentInParent<Canvas>() : null;
            if (vanillaCanvas != null)
            {
                if (canvas != null) canvas.sortingOrder = Math.Max(150, vanillaCanvas.sortingOrder + 1);
                if (ours != null && vanillaCanvas.GetComponent<CanvasScaler>() is CanvasScaler vs)
                {
                    ours.uiScaleMode = vs.uiScaleMode;
                    ours.referenceResolution = vs.referenceResolution;
                    ours.screenMatchMode = vs.screenMatchMode;
                    ours.matchWidthOrHeight = vs.matchWidthOrHeight;
                    ours.scaleFactor = vs.scaleFactor;
                    ours.referencePixelsPerUnit = vs.referencePixelsPerUnit;
                }
                RectTransform src = menuObj.GetComponent<RectTransform>();
                if (src != null && (src.rect.width > 1f || src.position.sqrMagnitude > 1f))
                {
                    Camera cam = vanillaCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : vanillaCanvas.worldCamera;
                    Vector3 worldCenter = src.rect.width > 1f && src.rect.height > 1f
                        ? src.TransformPoint(src.rect.center)
                        : src.position;
                    Vector2 screenPt = RectTransformUtility.WorldToScreenPoint(cam, worldCenter);
                    if (screenPt.x > 40f && screenPt.x < Screen.width - 40f
                        && screenPt.y > 40f && screenPt.y < Screen.height - 40f
                        && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvasGo.transform, screenPt, null, out Vector2 localPt))
                    {
                        wheelRoot.anchorMin = wheelRoot.anchorMax = wheelRoot.pivot = new Vector2(0.5f, 0.5f);
                        wheelRoot.anchoredPosition = localPt;
                        wheelRoot.localScale = Vector3.one;
                        wheelRoot.localRotation = Quaternion.identity;
                        wheelRoot.sizeDelta = new Vector2(wheelDiameter, wheelDiameter);
                        return;
                    }
                }
            }
            else if (ours != null)
            {
                ours.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                ours.referenceResolution = new Vector2(1920f, 1080f);
                ours.matchWidthOrHeight = 0.5f;
            }

            wheelRoot.anchorMin = wheelRoot.anchorMax = wheelRoot.pivot = new Vector2(0.80f, 0.50f);
            wheelRoot.anchoredPosition = Vector2.zero;
            wheelRoot.localScale = Vector3.one;
            wheelRoot.localRotation = Quaternion.identity;
            wheelRoot.sizeDelta = new Vector2(wheelDiameter, wheelDiameter);
        }

        private void EnsureBuilt()
        {
            if (built && canvasGo != null && wheelHostGo != null) return;
            DestroyUi();

            TMP_FontAsset font = AvFont.Font;
            RadialMenuMain rm = SceneSingleton<RadialMenuMain>.i;
            GameObject menuObj = GameAccess.GetMenuObject(rm);
            wheelDiameter = DefaultWheelDiameter;
            if (rm != null)
            {
                GameObject sectorObj = GameAccess.GetSectorObject(rm);
                if (sectorObj != null && sectorObj.GetComponent<RectTransform>() is RectTransform sectorRt
                    && sectorRt.sizeDelta.x >= 180f && sectorRt.sizeDelta.x <= 380f)
                {
                    wheelDiameter = Mathf.Round(sectorRt.sizeDelta.x);
                }
                TMP_Text t = GameAccess.GetSelectedActionText(rm);
                if (t != null && t.font != null) font = t.font;
            }

            float scale = wheelDiameter / DefaultWheelDiameter;
            float iconRadius = wheelDiameter * 0.34f;
            float iconSize = 36f * scale;
            float hubSize = wheelDiameter * 0.424f;

            // Always host on our own overlay canvas so RadialMenuMain.canvasGroup (alpha 0 when closed) never hides us.
            canvasGo = new GameObject("WingCommand.CommandWheelCanvas", typeof(Canvas), typeof(CanvasScaler));
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            wheelHostGo = new GameObject("WheelRoot", typeof(RectTransform), typeof(CanvasGroup));
            wheelRoot = (RectTransform)wheelHostGo.transform;
            wheelRoot.SetParent(canvasGo.transform, false);
            SyncCanvasAndPositionFromVanilla(menuObj);
            builtWithVanilla = menuObj != null;

            canvasGroup = wheelHostGo.GetComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            Sprite ringSprite = ProceduralRing();

            for (int i = 0; i < CommandWheelModel.SliceCount; i++)
            {
                WheelSlice s = CommandWheelModel.Slices[i];
                float centerDeg = RadialSelection.SectorAngle(i, CommandWheelModel.SliceCount);
                float startDeg = centerDeg - SectorFill * 180f;

                var wGo = new GameObject("Sector_" + s.Order, typeof(RectTransform), typeof(Image));
                var wRt = (RectTransform)wGo.transform;
                wRt.SetParent(wheelRoot, false);
                wRt.anchorMin = wRt.anchorMax = wRt.pivot = new Vector2(0.5f, 0.5f);
                wRt.sizeDelta = new Vector2(wheelDiameter, wheelDiameter);
                wRt.localRotation = Quaternion.Euler(0f, 0f, -startDeg);
                Image wImg = wGo.GetComponent<Image>();
                wImg.sprite = ringSprite;
                wImg.type = Image.Type.Filled;
                wImg.fillMethod = Image.FillMethod.Radial360;
                wImg.fillOrigin = (int)Image.Origin360.Top;
                wImg.fillClockwise = true;
                wImg.fillAmount = SectorFill;
                wImg.raycastTarget = false;
                wedges[i] = wImg;

                float rad = centerDeg * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Sin(rad) * iconRadius, Mathf.Cos(rad) * iconRadius);

                var iGo = new GameObject("Icon_" + s.Order, typeof(RectTransform), typeof(Image));
                var iRt = (RectTransform)iGo.transform;
                iRt.SetParent(wheelRoot, false);
                iRt.anchorMin = iRt.anchorMax = iRt.pivot = new Vector2(0.5f, 0.5f);
                iRt.anchoredPosition = pos + new Vector2(0f, 6f * scale);
                iRt.sizeDelta = new Vector2(iconSize, iconSize);
                Image iImg = iGo.GetComponent<Image>();
                iImg.sprite = IconFactory.Get(s.IconKey);
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;
                icons[i] = iImg;

                labels[i] = MakeText(wheelRoot, "Label_" + s.Order, pos + new Vector2(0f, -18f * scale),
                    new Vector2(68f * scale, 14f * scale), s.ShortLabel, 8.5f * scale, FontStyles.Bold, font,
                    TextAlignmentOptions.Center);
            }

            // Crisp thin outer rim overlay matching vanilla radial outline
            var rimGo = new GameObject("OuterRim", typeof(RectTransform), typeof(Image));
            var rimRt = (RectTransform)rimGo.transform;
            rimRt.SetParent(wheelRoot, false);
            rimRt.anchorMin = rimRt.anchorMax = rimRt.pivot = new Vector2(0.5f, 0.5f);
            rimRt.sizeDelta = new Vector2(wheelDiameter, wheelDiameter);
            outerRim = rimGo.GetComponent<Image>();
            outerRim.sprite = ProceduralOuterBorder();
            outerRim.color = new Color(0.86f, 0.90f, 0.92f, 0.52f);
            outerRim.raycastTarget = false;

            // Center hub disc (slightly overlaps ring inner edge to prevent seam artifacts)
            var hubGo = new GameObject("CenterHub", typeof(RectTransform), typeof(Image));
            var hubRt = (RectTransform)hubGo.transform;
            hubRt.SetParent(wheelRoot, false);
            hubRt.anchorMin = hubRt.anchorMax = hubRt.pivot = new Vector2(0.5f, 0.5f);
            hubRt.sizeDelta = new Vector2(hubSize, hubSize);
            hubFill = hubGo.GetComponent<Image>();
            hubFill.sprite = ProceduralDisc();
            hubFill.raycastTarget = false;

            hubTitle = MakeText(hubRt, "HubTitle", new Vector2(0f, 8f * scale),
                new Vector2(hubSize - 16f, 22f * scale), "WING", 12.5f * scale, FontStyles.Bold, font,
                TextAlignmentOptions.Center);
            hubSubtitle = MakeText(hubRt, "HubSub", new Vector2(0f, -14f * scale),
                new Vector2(hubSize - 16f, 16f * scale), "", 9f * scale, FontStyles.Normal, font,
                TextAlignmentOptions.Center);

            wheelHostGo.SetActive(false);
            if (canvasGo != null) canvasGo.SetActive(false);
            built = true;
        }

        private static TMP_Text MakeText(RectTransform parent, string name, Vector2 pos, Vector2 size,
            string text, float fontSize, FontStyles style, TMP_FontAsset font, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMax = fontSize;
            tmp.fontSizeMin = 6.5f;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static Sprite ProceduralRing()
        {
            if (proceduralRing != null) return proceduralRing;
            const int size = 512;
            const float inner = 0.42f, outer = 0.992f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "WmcWheelRing", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            float c = (size - 1) * 0.5f;
            float invR = 1f / c;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) * invR, dy = (y - c) * invR;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float aIn = Mathf.Clamp01((d - inner) * c / 1.5f);
                    float aOut = Mathf.Clamp01((outer - d) * c / 1.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, aIn * aOut));
                }
            tex.Apply(false, true);
            proceduralRing = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            proceduralRing.hideFlags = HideFlags.HideAndDontSave;
            return proceduralRing;
        }

        private static Sprite ProceduralOuterBorder()
        {
            if (proceduralOuterBorder != null) return proceduralOuterBorder;
            const int size = 512;
            const float radius = 0.992f;
            float halfWidth = 0.9f / ((size - 1) * 0.5f);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "WmcWheelRim", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            float c = (size - 1) * 0.5f;
            float invR = 1f / c;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) * invR, dy = (y - c) * invR;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float dist = Mathf.Abs(d - radius);
                    float a = Mathf.Clamp01(1f - (dist - halfWidth) * c / 1.35f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply(false, true);
            proceduralOuterBorder = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            proceduralOuterBorder.hideFlags = HideFlags.HideAndDontSave;
            return proceduralOuterBorder;
        }

        private static Sprite ProceduralDisc()
        {
            if (proceduralDisc != null) return proceduralDisc;
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "WmcWheelHub", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01((c - 1f - d) / 1.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply(false, true);
            proceduralDisc = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            proceduralDisc.hideFlags = HideFlags.HideAndDontSave;
            return proceduralDisc;
        }

        private static void DestroyUi()
        {
            if (canvasGo != null) UnityEngine.Object.Destroy(canvasGo);
            else if (wheelHostGo != null) UnityEngine.Object.Destroy(wheelHostGo);
            canvasGo = null;
            wheelHostGo = null;
            builtWithVanilla = false;
            canvasGroup = null;
            wheelRoot = null;
            hubFill = null;
            outerRim = null;
            hubTitle = hubSubtitle = null;
            built = false;
        }
    }

    /// <summary>Reports the 5-command wheel as active to camera/virtual-joystick checks in Nuclear Option.</summary>
    [HarmonyPatch(typeof(RadialMenuMain), nameof(RadialMenuMain.IsInUse))]
    internal static class WingCommandWheelPatches
    {
        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if (WingCommandWheel.IsOpen) __result = true;
        }
    }
}
