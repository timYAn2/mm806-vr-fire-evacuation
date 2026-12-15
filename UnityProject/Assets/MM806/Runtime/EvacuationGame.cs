// Orchestrates one training round:
//   Briefing (facilitator picks condition) -> Tutorial -> alarm -> Evacuation -> Feedback -> Reset.
// All rules and logging live in MM806.Core.EvacuationSession; this class only turns gaze and key
// input into session calls and keeps the scene views in sync with the session state.
// Desktop (keyboard/mouse) and phone (gyro + stereo) use exactly this code path.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    [RequireComponent(typeof(MaterialLibrary))]
    public class EvacuationGame : MonoBehaviour
    {
        [Header("Session")]
        public string layoutResource = "house_layout";
        [Tooltip("Seconds from alarm to timeout. <= 0 uses the layout default (120 s, the proposal's pilot value).")]
        public float timeLimitS = 0f;
        public float dwellSeconds = 1.5f;
        public float exitDwellSeconds = 3f;
        public float alarmDelayS = 2f;

        [Header("Display")]
        public bool showTimer = true;
        public bool showScoreToParticipant = false;  // Study mode default; the facilitator panel switches to Demo mode
        public bool recordFrameTimes = true;
        [Tooltip("Session id prefix. Automated runs use AUTO-S so they can never be mistaken for participant sessions.")]
        public string sessionIdPrefix = "S";

        enum UiState { Briefing, Tutorial, AlarmPending, Evacuation, Feedback }

        MaterialLibrary lib;
        HouseLayout layout;
        BuiltHouse house;
        HazardEffects hazards;
        PlayerRig rig;
        Hud hud;
        GazeInteractor gaze;
        MapPanel map;
        BeltFollower belt;
        Button3D mapButton, exitButton, lowButton;
        SceneLighting lighting;
        Button3D moveModeButton, qualityButton;
        string lastPassedDoor = "", lastPassedFrom = "";
        bool tutorialWasLow;
        Transform briefingPanel, feedbackPanel, readyPanel, waitPanel;
        TextMesh briefingStatus, feedbackTitle, feedbackBody, waitBody;
        Button3D startButton, modeButton;
        string pendingCondition;
        bool facilitatorVisible;
        bool readyPending;                   // READY panel waits until the return move has finished
        bool briefingStereo;                 // view mode shown on the facilitator panel (V key or phone button)
        int cornerTaps;
        float lastCornerTap;

        UiState state;
        EvacuationSession session;
        CsvEventLogger logger;
        double t0;
        double alarmPendingUntil;
        string lastLogPath = "";

        readonly List<string> tutorialSteps = new List<string>();
        int stepIndex;
        double stepStartedAt;
        float yawTravel, lastYaw;
        bool pendingStepComplete, tutorialMapOpened;
        Vector3 mapAnchorPos;
        bool mapPractice;

        readonly List<float> traceT = new List<float>(), traceX = new List<float>(), traceZ = new List<float>(), traceYaw = new List<float>();
        readonly List<string> tracePhase = new List<string>(), traceNode = new List<string>();
        double nextTraceAt;
        const double TraceInterval = 0.2;   // 5 Hz position trace

        readonly List<float> frameMs = new List<float>();
        // frames from START (session begin) for the first StartupWindowS seconds: the "stutter on entering" moment
        const float StartupWindowS = 15f;
        readonly List<float> startMs = new List<float>(), startT = new List<float>();
        readonly List<string> startPhase = new List<string>();
        readonly Dictionary<string, double> doorTouchedAt = new Dictionary<string, double>();
        readonly List<double> frameT = new List<double>();
        readonly List<string> frameNode = new List<string>();
        string perfSummary = "";

        public EvacuationSession Session { get { return session; } }
        public string LastLogPath { get { return lastLogPath; } }

        // ---- automation hooks (scripted walkthrough / tests); they go through the same callbacks as gaze
        public BuiltHouse House { get { return house; } }
        public PlayerRig Rig { get { return rig; } }
        public Button3D MapButton { get { return mapButton; } }
        public Button3D ExitButton { get { return exitButton; } }
        public Button3D StayLowButton { get { return lowButton; } }
        public Button3D ReadyButton { get; private set; }
        public Button3D CloseMapButton { get { return mapButton; } }   // the belt button is the only close control
        public string TutorialStepNow { get { return state == UiState.Tutorial ? CurrentStep : ""; } }
        public bool InEvacuation { get { return state == UiState.Evacuation; } }
        public float SecondsSinceAlarm { get { return session != null && session.AlarmTime.HasValue ? (float)(T() - session.AlarmTime.Value) : 0f; } }
        public bool ShowingFeedback { get { return state == UiState.Feedback && feedbackShowAt < 0; } }
        public bool InBriefing { get { return state == UiState.Briefing; } }
        public void AutomationBegin(string condition) { BeginSession(condition); }
        public void AutomationRestart() { GoBriefing(); }
        public void AutomationShowFacilitator(bool on) { if (state == UiState.Briefing) ShowFacilitator(on); }

        double T() { return Time.unscaledTimeAsDouble - t0; }

        // ================================================================== setup
        void Start()
        {
            lib = GetComponent<MaterialLibrary>();
            lib.EnsureFallbacks();
            var asset = Resources.Load<TextAsset>(layoutResource);
            if (asset == null) { Debug.LogError("[MM806] Resources/" + layoutResource + ".json not found"); enabled = false; return; }
            layout = JsonUtility.FromJson<HouseLayout>(asset.text);
            layout.Validate();
            if (timeLimitS <= 0) timeLimitS = layout.default_time_limit_s;
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60;   // iOS/Android cap at 30 fps unless asked
                QualitySettings.vSyncCount = 0;
            }

            // phones start on the Low tier (no fire shadow, one pixel light, lighter models); the facilitator can switch
            if (Application.isMobilePlatform) Quality.High = false;
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool("MM806_Low", false)) Quality.High = false;   // perf comparison runs
#endif
            house = HouseBuilder.Build(layout, lib, transform);
            hazards = new GameObject("Hazards").AddComponent<HazardEffects>();
            hazards.transform.SetParent(transform, false);
            hazards.Build(layout, lib, hazards.transform);

            rig = new GameObject("PlayerRig").AddComponent<PlayerRig>();
            rig.Build(lib);
            hazards.viewer = rig.Head;
            lighting = new GameObject("Lighting").AddComponent<SceneLighting>();
            lighting.transform.SetParent(transform, false);
            lighting.Build(house, layout, lib, rig.Head);
            hazards.lighting = lighting;
            CastFireShadows();
            hud = rig.gameObject.AddComponent<Hud>();
            hud.Build(rig.Head);
            gaze = rig.gameObject.AddComponent<GazeInteractor>();
            gaze.head = rig.Head;
            gaze.hud = hud;
            gaze.defaultDwell = dwellSeconds;
            gaze.Build(lib);

            map = new GameObject("Map").AddComponent<MapPanel>();
            map.Build(layout, lib);
            map.closeButton.onActivate = () => RequestMap(false);

            var beltGo = new GameObject("Belt");
            belt = beltGo.AddComponent<BeltFollower>();
            belt.head = rig.Head;
            mapButton = Button3D.Create(beltGo.transform, "MapButton", "MAP", new Vector3(-0.32f, 0, 0), new Vector2(0.28f, 0.1f), new Color(0.15f, 0.35f, 0.6f, 0.9f), lib);
            mapButton.hint = "Open / close the map";
            mapButton.onActivate = () => RequestMap(session != null && !session.MapOpen);
            lowButton = Button3D.Create(beltGo.transform, "StayLowButton", "STAY LOW", new Vector3(0f, 0, 0), new Vector2(0.28f, 0.1f), new Color(0.35f, 0.3f, 0.12f, 0.9f), lib);
            lowButton.hint = "Crouch below the smoke / stand up";
            lowButton.onActivate = ToggleLow;
            exitButton = Button3D.Create(beltGo.transform, "ExitButton", "EXIT", new Vector3(0.32f, 0, 0), new Vector2(0.28f, 0.1f), new Color(0.45f, 0.12f, 0.12f, 0.9f), lib);
            exitButton.hint = "Keep looking to stop the session";
            exitButton.dwellSeconds = exitDwellSeconds;
            exitButton.onActivate = QuitSession;

            BuildBriefingPanel();
            BuildFeedbackPanel();
            BuildReadyPanel();

            foreach (var kv in house.doors)
            {
                var id = kv.Key;
                kv.Value.onActivate = () => OnDoorGaze(id);
                var ld = layout.Door(id);
                if (ld != null && ld.hot) kv.Value.dwellSeconds = Mathf.Max(3f, dwellSeconds * 2f);
                var highlight = kv.Value.onHighlight;
                kv.Value.onHighlight = h => { if (highlight != null) highlight(h); if (h) OnDoorTouch(id); };
            }
            foreach (var kv in house.markers)
            {
                var id = kv.Key;
                kv.Value.onActivate = () => OnMarkerGaze(id);
            }
            WarmUp();
            lighting.RenderProbeOnce();
            DoorView.SfxVolume = 0.5f * hazards.Volume;   // same scale as after a volume change
            GoBriefing();
#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool("MM806_Walkthrough", false))
            {
                UnityEditor.SessionState.SetBool("MM806_Walkthrough", false);
                gameObject.AddComponent<ScriptedWalkthrough>();
            }
            if (UnityEditor.SessionState.GetBool("MM806_Tour", false))
            {
                UnityEditor.SessionState.SetBool("MM806_Tour", false);
                gameObject.AddComponent<CameraTour>();
            }
            if (UnityEditor.SessionState.GetBool("MM806_Demo", false))
            {
                UnityEditor.SessionState.SetBool("MM806_Demo", false);
                gameObject.AddComponent<DemoWalkthrough>();
            }
#endif
        }

        Transform Panel(string name, Vector2 size, out TextMesh title, out TextMesh body, string titleText)
        {
            var root = new GameObject(name).transform;
            var bg = MaterialLibrary.CreateQuad();
            bg.name = "Backdrop";
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(root, false);
            bg.transform.localPosition = new Vector3(0, 0, 0.01f);
            bg.transform.localScale = new Vector3(size.x, size.y, 1);
            bg.GetComponent<Renderer>().sharedMaterial = lib.overlay;
            MaterialLibrary.SetColor(bg.GetComponent<Renderer>(), new Color(0.05f, 0.06f, 0.08f, 0.88f));
            title = MaterialLibrary.MakeText(root, "Title", titleText, new Vector3(0, size.y / 2 - 0.09f, 0), 0.075f, Color.white);
            body = MaterialLibrary.MakeText(root, "Body", "", new Vector3(-size.x / 2 + 0.08f, size.y / 2 - 0.2f, 0), 0.045f, new Color(0.9f, 0.92f, 0.95f), TextAnchor.UpperLeft, TextAlignment.Left);
            return root;
        }

        void BuildBriefingPanel()
        {
            // participant view: neutral, never names the condition
            TextMesh waitTitle;
            waitPanel = Panel("WaitPanel", new Vector2(1.3f, 0.62f), out waitTitle, out waitBody, "Residential Fire Evacuation Training");
            startButton = Button3D.Create(waitPanel, "Start", "START", new Vector3(0, -0.2f, -0.01f), new Vector2(0.4f, 0.12f), new Color(0.15f, 0.45f, 0.25f, 0.95f), lib);
            startButton.hint = "Keep looking to begin";
            startButton.onActivate = () => { if (state == UiState.Briefing && pendingCondition != null) BeginSession(pendingCondition); };

            // facilitator view: F key, or triple-tap the top-left corner of the phone screen
            TextMesh title;
            briefingPanel = Panel("FacilitatorPanel", new Vector2(1.5f, 1.3f), out title, out briefingStatus, "Facilitator setup");
            var c = new Color(0.15f, 0.35f, 0.55f, 0.95f);
            Button3D.Create(briefingPanel, "CondMap", "A: map available", new Vector3(-0.36f, 0.08f, -0.01f), new Vector2(0.66f, 0.12f), c, lib).onActivate = () => SelectCondition(EvacuationSession.ConditionMap);
            Button3D.Create(briefingPanel, "CondNoMap", "B: no map", new Vector3(0.36f, 0.08f, -0.01f), new Vector2(0.66f, 0.12f), c, lib).onActivate = () => SelectCondition(EvacuationSession.ConditionNoMap);
            modeButton = Button3D.Create(briefingPanel, "Mode", "Mode: Study", new Vector3(0.45f, 0.48f, -0.01f), new Vector2(0.44f, 0.09f), new Color(0.3f, 0.3f, 0.36f, 0.95f), lib);
            modeButton.onActivate = ToggleMode;
            var g = new Color(0.25f, 0.25f, 0.3f, 0.95f);
            Button3D.Create(briefingPanel, "VolDown", "Volume -", new Vector3(-0.54f, -0.1f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => ChangeVolume(-0.1f);
            Button3D.Create(briefingPanel, "VolUp", "Volume +", new Vector3(-0.2f, -0.1f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => ChangeVolume(0.1f);
            Button3D.Create(briefingPanel, "TimeDown", "Time -15 s", new Vector3(0.2f, -0.1f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => ChangeTimeLimit(-15f);
            Button3D.Create(briefingPanel, "TimeUp", "Time +15 s", new Vector3(0.54f, -0.1f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => ChangeTimeLimit(15f);
            // lens calibration on the phone itself (saved in PlayerPrefs by the compositor)
            Button3D.Create(briefingPanel, "LensIn", "Lens spacing -", new Vector3(-0.54f, -0.26f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => Lens(-1, 0);
            Button3D.Create(briefingPanel, "LensOut", "Lens spacing +", new Vector3(-0.2f, -0.26f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => Lens(1, 0);
            Button3D.Create(briefingPanel, "DistLess", "Distortion -", new Vector3(0.2f, -0.26f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => Lens(0, -1);
            Button3D.Create(briefingPanel, "DistMore", "Distortion +", new Vector3(0.54f, -0.26f, -0.01f), new Vector2(0.3f, 0.1f), g, lib).onActivate = () => Lens(0, 1);
            moveModeButton = Button3D.Create(briefingPanel, "MoveMode", "Move: smooth", new Vector3(-0.37f, -0.42f, -0.01f), new Vector2(0.64f, 0.1f), g, lib);
            moveModeButton.onActivate = () => { rig.SetSmoothMove(!rig.smoothMove); UpdateBriefingText(); };
            qualityButton = Button3D.Create(briefingPanel, "Quality", "Quality: High", new Vector3(0.37f, -0.42f, -0.01f), new Vector2(0.64f, 0.1f), g, lib);
            qualityButton.onActivate = () => { Quality.High = !Quality.High; UpdateBriefingText(); };
        }

        void Lens(int separation, int distortion)
        {
            if (rig.Lens == null) return;
            if (separation != 0) rig.Lens.AdjustSeparation(separation * rig.separationStep);
            if (distortion != 0) rig.Lens.AdjustDistortion(distortion * rig.distortionStep);
        }

        /// <summary>Only the fire light casts a shadow (High tier): furniture in the burning room casts, floors and walls receive.</summary>
        void CastFireShadows()
        {
            if (layout.fires.Length == 0) return;
            var f = layout.fires[0];
            var area = new Bounds(new Vector3(f.x, 1.3f, f.z), new Vector3(9f, 2.8f, 9f));
            foreach (var r in house.root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || !area.Intersects(r.bounds)) continue;
                r.receiveShadows = true;
                bool small = r.bounds.size.y < 2.2f && r.bounds.size.x < 4f && r.bounds.size.z < 4f;
                r.shadowCastingMode = small ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void BuildFeedbackPanel()
        {
            feedbackPanel = Panel("FeedbackPanel", new Vector2(1.5f, 1.05f), out feedbackTitle, out feedbackBody, "");
            Button3D.Create(feedbackPanel, "Restart", "Restart", new Vector3(0, -0.42f, -0.01f), new Vector2(0.4f, 0.11f), new Color(0.15f, 0.45f, 0.25f, 0.95f), lib).onActivate = GoBriefing;
            feedbackPanel.gameObject.SetActive(false);
        }

        void BuildReadyPanel()
        {
            readyPanel = new GameObject("ReadyPanel").transform;
            var b = Button3D.Create(readyPanel, "Ready", "READY", Vector3.zero, new Vector2(0.4f, 0.14f), new Color(0.15f, 0.45f, 0.25f, 0.95f), lib);
            b.hint = "Keep looking to start";
            ReadyButton = b;
            b.onActivate = () => { if (state == UiState.Tutorial && CurrentStep == "ready") CompleteStep(); };
            readyPanel.gameObject.SetActive(false);
        }

        void PlaceInFront(Transform panel, float distance, float dy)
        {
            var rot = Quaternion.Euler(0, rig.HeadWorldYaw, 0);
            panel.position = rig.Head.position + rot * new Vector3(0, dy, distance);
            panel.rotation = rot;
        }

        // ================================================================== flow
        void GoBriefing()
        {
            CloseLogger();
            session = null;
            state = UiState.Briefing;
            pendingStepComplete = false;
            feedbackShowAt = -1f;
            hazards.StopAll();
            lighting.ResetLights();
            rig.SetLow(false);
            if (lowButton != null) lowButton.SetText("STAY LOW");
            if (house.neighbour != null) house.neighbour.waving = false;
            hud.SetSmokeEdge(0f);
            hud.SetAlarm(false);
            hud.SetTimer("");
            map.Hide();
            foreach (var d in layout.doors) house.doors[d.id].SetOpen(d.open_initially, true);
            var start = layout.Node(layout.start_node);
            rig.PlaceAt(HouseBuilder.NodePos(start), layout.start_yaw_deg);
            gaze.Clear();
            feedbackPanel.gameObject.SetActive(false);
            readyPanel.gameObject.SetActive(false);
            belt.gameObject.SetActive(false);
            pendingCondition = null;
            ShowFacilitator(false);
            RefreshInteractables();
            UpdateBriefingText();
            hud.SetMessage("");
        }

        void ShowFacilitator(bool on)
        {
            facilitatorVisible = on;
            briefingPanel.gameObject.SetActive(on);
            waitPanel.gameObject.SetActive(!on);
            if (on) { PlaceInFront(briefingPanel, 1.8f, -0.05f); UiAnim.Pop(briefingPanel); }
            else { PlaceInFront(waitPanel, 1.7f, -0.05f); UiAnim.Pop(waitPanel); }
            startButton.SetVisible(pendingCondition != null);
            waitBody.text = pendingCondition == null
                ? "Sit comfortably and look around.\nThe facilitator will start the session."
                : "Put on the headset and sit comfortably.\nWhen you are ready, look at START.";
            UpdateBriefingText();
        }

        /// <summary>Facilitator picks the condition; the participant only sees a neutral START panel.</summary>
        void SelectCondition(string condition)
        {
            if (state != UiState.Briefing) return;
            pendingCondition = condition;
            ShowFacilitator(false);
        }

        void ToggleMode()
        {
            showScoreToParticipant = !showScoreToParticipant;
            UpdateBriefingText();
        }

        void UpdateBriefingText()
        {
            if (briefingStatus == null) return;
            if (modeButton != null) modeButton.SetText(showScoreToParticipant ? "Mode: Demo" : "Mode: Study");
            if (moveModeButton != null) moveModeButton.SetText(rig.smoothMove ? "Move: smooth" : "Move: instant");
            if (qualityButton != null) qualityButton.SetText(Quality.High ? "Quality: High" : "Quality: Low (phone fallback)");
            briefingStatus.text = string.Format(CultureInfo.InvariantCulture,
                "Time limit: {0:0} s     Alarm volume: {1:0}%\nDevice: {2}   {3}\nNext: {4}   (keys 1 / 2, F hides this panel)",
                timeLimitS, hazards.Volume * 100f, SystemInfo.deviceModel, rig.Stereo ? "stereo (headset)" : "desktop view",
                pendingCondition == null ? "not chosen" : pendingCondition);
        }

        void BeginSession(string condition)
        {
            if (state != UiState.Briefing) return;
            var id = NewSessionId();
            lastLogPath = Path.Combine(Application.persistentDataPath, "MM806_sessions", id + ".csv");
            logger = new CsvEventLogger(lastLogPath);
            session = new EvacuationSession(layout, id, condition, timeLimitS, logger);
            session.Logged += OnLogged;
            t0 = Time.unscaledTimeAsDouble;
            startMs.Clear(); startT.Clear(); startPhase.Clear(); doorTouchedAt.Clear();
            lastPassedDoor = ""; lastPassedFrom = ""; tutorialWasLow = false;
            rig.SetLow(false);
            hazards.viewerLow = false;
            session.Begin(T());
            session.LogRuntime("CONFIG", "runtime", string.Format(CultureInfo.InvariantCulture,
                "app={0};unity={1};platform={2};device={3};stereo={4};dwell_s={5:0.00};volume={6:0.00};quality={7};move={8}",
                Application.version, Application.unityVersion, Application.platform, SystemInfo.deviceModel.Replace(";", " "),
                rig.Stereo ? 1 : 0, dwellSeconds, hazards.Volume, Quality.High ? "high" : "low", rig.smoothMove ? "smooth" : "instant"), T());
            Debug.Log("[MM806] Session " + id + " (" + condition + ") logging to " + lastLogPath);

            briefingPanel.gameObject.SetActive(false);
            waitPanel.gameObject.SetActive(false);
            pendingCondition = null;
            traceT.Clear(); traceX.Clear(); traceZ.Clear(); traceYaw.Clear(); tracePhase.Clear(); traceNode.Clear();
            nextTraceAt = 0;
            tutorialSteps.Clear();
            tutorialSteps.AddRange(new[] { "look_around", "move", "door", "low" });
            if (session.MapAllowed) tutorialSteps.Add("map");
            tutorialSteps.Add("return");
            tutorialSteps.Add("ready");
            stepIndex = 0;
            tutorialMapOpened = false;
            state = UiState.Tutorial;
            belt.gameObject.SetActive(true);
            belt.SnapNow();
            ShowTutorialStep();
        }

        string CurrentStep { get { return stepIndex < tutorialSteps.Count ? tutorialSteps[stepIndex] : ""; } }

        string TutorialTargetNode()
        {
            foreach (var n in layout.nodes) if (n.tutorial && n.id != layout.start_node) return n.id;
            return layout.start_node;
        }

        string TutorialDoor()
        {
            foreach (var d in layout.doors) if (d.tutorial) return d.id;
            return "";
        }

        void ShowTutorialStep()
        {
            stepStartedAt = T();
            yawTravel = 0;
            lastYaw = rig.HeadWorldYaw;
            readyPanel.gameObject.SetActive(false);
            switch (CurrentStep)
            {
                case "look_around":
                    hud.SetMessage("Look around the room.\nTurn your head slowly left and right.");
                    break;
                case "move":
                    hud.SetMessage("Look at the glowing circle on the floor and keep\nlooking (or press the button) to move there.");
                    break;
                case "door":
                    hud.SetMessage("Doors work the same way. Look at the closet door:\nyou feel whether it is hot or cool. Keep looking to open it.");
                    break;
                case "low":
                    hud.SetMessage("Smoke rises, so the air is clearer near the floor.\nLook down at STAY LOW to crouch, then again to stand.");
                    break;
                case "map":
                    hud.SetMessage("Look down at MAP and keep looking to open a\npractice map. Close it the same way.");
                    break;
                case "return":
                    hud.SetMessage("Move back to the middle of the room.");
                    break;
                case "ready":
                    hud.SetMessage("When the alarm sounds, leave the house and go to the\nASSEMBLY POINT sign in front of the house. Look at READY.");
                    // the "return" move may still be gliding: place READY in front only once the player has
                    // arrived, otherwise they glide past it and see it mirrored from behind
                    readyPending = true;
                    break;
            }
            // a step whose goal is already met (e.g. the participant walked back early) completes at once
            if ((CurrentStep == "move" && session.CurrentNode == TutorialTargetNode()) ||
                (CurrentStep == "return" && session.CurrentNode == layout.start_node) ||
                (CurrentStep == "door" && session.IsDoorOpen(TutorialDoor())))
                pendingStepComplete = true;
            RefreshInteractables();
        }

        void CompleteStep()
        {
            if (session == null || state != UiState.Tutorial) return;
            var step = CurrentStep;
            session.TutorialStep(step, T());
            stepIndex++;
            if (step == "ready")
            {
                readyPanel.gameObject.SetActive(false);
                hud.SetMessage("");
                state = UiState.AlarmPending;
                alarmPendingUntil = T() + alarmDelayS;
                hazards.PrepareAlarm();
                RefreshInteractables();
                return;
            }
            ShowTutorialStep();
        }

        void OnLogged(EventRecord r)
        {
            switch (r.Event)
            {
                case "ALARM_START":
                    rig.PlaceAt(HouseBuilder.NodePos(layout.Node(layout.start_node)), layout.start_yaw_deg);
                    belt.SnapNow();
                    hazards.StartAlarm();
                    lighting.OnAlarm();
                    hud.SetAlarm(true);
                    hud.Toast("Get out of the house and go to the assembly point.", 5f);
                    state = UiState.Evacuation;
                    frameMs.Clear(); frameT.Clear(); frameNode.Clear();
                    RefreshInteractables();
                    break;
                case "MAP_CLOSE":
                    map.Hide();
                    mapButton.SetText("MAP");
                    if (state == UiState.Tutorial && CurrentStep == "map" && tutorialMapOpened && r.ObjectId == "user") pendingStepComplete = true;
                    break;
                case "MAP_OPEN":
                    if (r.Phase == "tutorial") tutorialMapOpened = true;
                    break;
                case "ARRIVE_NODE":
                    if (state == UiState.Evacuation && hazards.FogAt(HouseBuilder.NodePos(layout.Node(r.ToNode))) > 0.1f)
                        hud.Toast("Thick smoke - hard to see and to breathe.", 3f);
                    if (state == UiState.Tutorial && ((CurrentStep == "move" && r.ToNode == TutorialTargetNode()) ||
                                                      (CurrentStep == "return" && r.ToNode == layout.start_node)))
                        pendingStepComplete = true;
                    break;
                case "DOOR_OPEN":
                    if (state == UiState.Tutorial && CurrentStep == "door" && r.ObjectId == TutorialDoor()) pendingStepComplete = true;
                    break;
                case "SESSION_END":
                    // defer the end screen until the last teleport fade has finished
                    state = UiState.Feedback;
                    pendingEndReason = r.Value;
                    feedbackShowAt = Time.unscaledTime + 0.6f;
                    hud.SetAlarm(false);
                    hud.SetTimer("");
                    hud.SetSmokeEdge(0f);
                    belt.gameObject.SetActive(false);
                    map.Hide();
                    if (r.Value == EndReason.Arrived)
                    {
                        hazards.Arrived();
                        if (house.neighbour != null) house.neighbour.waving = true;
                    }
                    RefreshInteractables();
                    break;
            }
        }

        string pendingEndReason = "";
        float feedbackShowAt = -1f;

        void EnterFeedback(string reason)
        {
            state = UiState.Feedback;
            feedbackShowAt = -1f;
            hud.SetAlarm(false);
            hud.SetTimer("");
            hud.SetMessage("");
            hud.Toast("", 0f);
            hazards.Quieten();
            map.Hide();
            belt.gameObject.SetActive(false);
            readyPanel.gameObject.SetActive(false);
            WriteFrameTimes();
            WriteTrace();
            var s = session;
            CloseLogger();
            RefreshInteractables();

            switch (reason)
            {
                case EndReason.Arrived: feedbackTitle.text = "You reached the assembly point"; break;
                case EndReason.Timeout: feedbackTitle.text = "Time is up"; break;
                default: feedbackTitle.text = "Session stopped"; break;
            }
            feedbackTitle.color = reason == EndReason.Arrived ? new Color(0.5f, 1f, 0.55f) : new Color(1f, 0.75f, 0.4f);
            RenderFeedbackBody(s);
            feedbackPanel.gameObject.SetActive(true);
            // level with the eyes regardless of where the participant was looking when they arrived
            PlaceInFront(feedbackPanel, 1.7f, -0.05f);
            UiAnim.Pop(feedbackPanel);
        }

        void RenderFeedbackBody(EvacuationSession s)
        {
            if (s == null) return;
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "Time since alarm: {0:0.0} s (limit {1:0} s)\n", s.DurationSinceAlarm, s.TimeLimitS);
            if (s.EndReasonValue == EndReason.Timeout) sb.Append("In a real fire, get out at once and call 911.\n");
            if (s.EndReasonValue == EndReason.Arrived) sb.Append("Call 911 from outside. Never go back in.\n");
            sb.Append("Remember:\n - feel a door before you open it\n - use the exit away from the fire\n - close doors behind you; never go back inside\n");
            if (showScoreToParticipant)
            {
                sb.AppendFormat("Route errors: {0}  (entered fire side {1}, tried to pass fire {2})\n", s.RouteErrors, s.WrongBranchEntries, s.BlockedAttempts);
                if (s.MapAllowed) sb.AppendFormat(CultureInfo.InvariantCulture, "Map opened: {0}x, {1:0.0} s\n", s.MapOpensEvac, s.MapOpenTimeEvac);
                var labels = new List<string>();
                foreach (var n in s.EvacPath) labels.Add(layout.Node(n).label);
                sb.Append("Path: ").Append(Wrap(string.Join(" > ", labels.ToArray()), 58)).Append('\n');
                if (perfSummary.Length > 0) sb.Append(perfSummary).Append('\n');
            }
            if (showScoreToParticipant) sb.Append("Log: ").Append(Path.GetFileName(lastLogPath)).Append("\n(R or Restart for the next round, S shows/hides details)");
            feedbackBody.text = sb.ToString();
        }

        static string Wrap(string s, int width)
        {
            var sb = new StringBuilder();
            int col = 0;
            foreach (var word in s.Split(' '))
            {
                if (col + word.Length > width) { sb.Append("\n      "); col = 6; }
                sb.Append(word).Append(' ');
                col += word.Length + 1;
            }
            return sb.ToString().TrimEnd();
        }

        void QuitSession()
        {
            if (session != null && !session.Ended) session.Quit(T());
        }

        // ================================================================== interaction
        void OnMarkerGaze(string nodeId)
        {
            if (session == null || (state != UiState.Tutorial && state != UiState.Evacuation)) return;
            var from = session.CurrentNode;
            var reason = session.RequestTeleport(nodeId, T());
            switch (reason)
            {
                case TeleportReason.Moved:
                    {
                        var e = layout.EdgeBetween(from, nodeId);
                        if (e != null && e.HasDoor) { lastPassedDoor = e.door; lastPassedFrom = from; }
                        rig.TeleportTo(HouseBuilder.NodePos(layout.Node(nodeId)));
                    }
                    break;
                case TeleportReason.DoorClosed: hud.Toast("The door is closed."); break;
                case TeleportReason.Blocked: hud.Toast("Too dangerous - the fire blocks this way."); hud.Flash("FIRE", 1.5f); rig.Recoil(); hud.FlashEdge(new Color(1f, 0.2f, 0.1f), 0.6f); break;
                case TeleportReason.TutorialArea: hud.Toast("Stay in this room for the practice."); break;
            }
            RefreshInteractables();
        }

        void OnDoorGaze(string doorId)
        {
            if (session == null || (state != UiState.Tutorial && state != UiState.Evacuation)) return;
            var ld = layout.Door(doorId);
            if (ld != null && ld.hot && state == UiState.Evacuation && !session.IsDoorOpen(doorId))
            {
                double touched;
                if (!doorTouchedAt.TryGetValue(doorId, out touched) || T() - touched < 1.0) return;  // feel it first
            }
            if (session.ToggleDoor(doorId, T()))
            {
                bool open = session.IsDoorOpen(doorId);
                house.doors[doorId].SetOpen(open);
                hazards.DoorChanged(doorId, open);
                // closing the door you just came through slows the smoke behind you (safety habit, never scored)
                if (!open && state == UiState.Evacuation && doorId == lastPassedDoor && session.CurrentNode != lastPassedFrom)
                {
                    session.LogRuntime("DOOR_CLOSED_BEHIND", doorId, "room=" + RoomAt(rig.transform.position), T());
                    hazards.DoorClosedBehind(rig.transform.position);
                    lastPassedDoor = "";
                }
            }
            RefreshInteractables();
        }

        /// <summary>Gaze resting on a closed door "touches" it: hot doors warn of fire behind them. Logged, never a route error.</summary>
        void OnDoorTouch(string doorId)
        {
            if (session == null || (state != UiState.Tutorial && state != UiState.Evacuation)) return;
            if (!session.CanUseDoor(doorId) || session.IsDoorOpen(doorId)) return;
            var d = layout.Door(doorId);
            bool hot = d != null && d.hot && state == UiState.Evacuation;
            session.LogRuntime("DOOR_TOUCH", doorId, hot ? "hot=1" : "hot=0", T());
            if (!doorTouchedAt.ContainsKey(doorId)) doorTouchedAt[doorId] = T();
            hud.Toast(hot ? "The door feels HOT. Fire may be behind it." : "The door feels cool.", 2.5f);
        }

        string RoomAt(Vector3 p)
        {
            foreach (var r in layout.rooms)
                if (p.x >= r.x1 && p.x <= r.x2 && p.z >= r.z1 && p.z <= r.z2) return r.name.Replace(' ', '_');
            return "outside";
        }

        /// <summary>STAY LOW: crouch to 0.9 m eye height (below the smoke layer, fog x 0.4) or stand up. Logged, never scored.</summary>
        void ToggleLow()
        {
            if (session == null || (state != UiState.Tutorial && state != UiState.AlarmPending && state != UiState.Evacuation)) return;
            if (state == UiState.Tutorial && CurrentStep != "low" && !tutorialWasLow) return;   // not introduced yet
            bool low = !rig.IsLow;
            rig.SetLow(low);
            hazards.viewerLow = low;
            lowButton.SetText(low ? "STAND UP" : "STAY LOW");
            session.LogRuntime("STAY_LOW", "user", low ? "on" : "off", T());
            if (state == UiState.Tutorial && CurrentStep == "low")
            {
                if (low) tutorialWasLow = true;
                else if (tutorialWasLow) pendingStepComplete = true;
            }
        }

        void RequestMap(bool open)
        {
            if (session == null || (state != UiState.Tutorial && state != UiState.Evacuation)) return;
            if (state == UiState.Tutorial && open && CurrentStep != "map" && !tutorialMapOpened) return; // not introduced yet
            mapPractice = session.Phase == SessionPhase.Tutorial;
            if (session.SetMap(open, T()) && open)
            {
                map.ShowAt(rig.Head, mapPractice);
                map.UpdateYouAreHere(rig.transform.position, rig.HeadWorldYaw);
                mapAnchorPos = rig.transform.position;
            }
            mapButton.SetText(session.MapOpen ? "CLOSE MAP" : "MAP");
        }

        void ChangeVolume(float delta)
        {
            hazards.SetVolume(hazards.Volume + delta);
            DoorView.SfxVolume = 0.5f * hazards.Volume;
            if (session != null) session.LogRuntime("VOLUME_CHANGE", "alarm", hazards.Volume.ToString("0.00", CultureInfo.InvariantCulture), T());
            UpdateBriefingText();
        }

        void ChangeTimeLimit(float delta)
        {
            if (state != UiState.Briefing) return;
            timeLimitS = Mathf.Clamp(timeLimitS + delta, 30f, 600f);
            UpdateBriefingText();
        }

        void RefreshInteractables()
        {
            bool active = session != null && (state == UiState.Tutorial || state == UiState.Evacuation)
                          && !(state == UiState.Tutorial && CurrentStep == "look_around");
            var neighbours = active ? layout.Neighbours(session.CurrentNode) : new List<string>();
            foreach (var kv in house.markers)
            {
                var reason = active && neighbours.Contains(kv.Key) ? session.CanTeleport(kv.Key) : TeleportReason.NotAdjacent;
                kv.Value.SetReason(reason);
                // A blocked target lies beyond the fire (often behind a door), where gaze cannot reach it.
                // Its marker is shown on the near side of the obstacle instead, so trying that way is possible
                // (and logged as an attempt), exactly as the rules intend.
                var node = layout.Node(kv.Key);
                var home = HouseBuilder.NodePos(node);
                if (reason == TeleportReason.Blocked)
                {
                    var from = HouseBuilder.NodePos(layout.Node(session.CurrentNode));
                    var edge = layout.EdgeBetween(session.CurrentNode, kv.Key);
                    Vector3 approach = Vector3.Lerp(from, home, 0.55f);
                    var door = edge != null && edge.HasDoor ? layout.Door(edge.door) : null;
                    if (door != null)
                    {
                        var c = door.axis == "x" ? new Vector3(door.hinge_x + door.width / 2, 0, door.hinge_z) : new Vector3(door.hinge_x, 0, door.hinge_z + door.width / 2);
                        approach = c + (from - c).normalized * 0.75f;
                    }
                    kv.Value.transform.position = approach;
                }
                else
                {
                    // A target behind a door is often not in line of sight through the narrow opening
                    // (e.g. kitchen -> living room through D_KL). Draw its marker just past the doorway.
                    var pos = home;
                    var edge = active && neighbours.Contains(kv.Key) ? layout.EdgeBetween(session.CurrentNode, kv.Key) : null;
                    var door = edge != null && edge.HasDoor ? layout.Door(edge.door) : null;
                    if (door != null)
                    {
                        var c = door.axis == "x" ? new Vector3(door.hinge_x + door.width / 2, 0, door.hinge_z) : new Vector3(door.hinge_x, 0, door.hinge_z + door.width / 2);
                        // on the line from the participant through the centre of the opening, 0.9 m beyond it
                        var from = HouseBuilder.NodePos(layout.Node(session.CurrentNode));
                        var through = c - from; through.y = 0f;
                        if (Vector3.Distance(home, c) > 0.8f && through.sqrMagnitude > 0.01f) pos = c + through.normalized * 0.9f;
                    }
                    kv.Value.transform.position = pos;
                }
            }
            foreach (var kv in house.doors)
            {
                kv.Value.SetUsable(active && session.CanUseDoor(kv.Key));
                if (session != null && kv.Value.Open != session.IsDoorOpen(kv.Key)) kv.Value.SetOpen(session.IsDoorOpen(kv.Key));
            }
            bool showMap = active && session.MapAllowed && (state == UiState.Evacuation || CurrentStep == "map" || tutorialMapOpened);
            mapButton.SetVisible(showMap);
            lowButton.SetVisible(active && (state != UiState.Tutorial || CurrentStep == "low" || tutorialWasLow));
            exitButton.SetVisible(session != null && !session.Ended && (state == UiState.Tutorial || state == UiState.AlarmPending || state == UiState.Evacuation));
            var here = session != null ? layout.Node(session.CurrentNode) : null;
            house.assemblySignText.SetActive(here != null && here.route == "outside");
        }

        // ================================================================== per frame
        void Update()
        {
            if (layout == null) return;
            if (recordFrameTimes && session != null && session.Phase != SessionPhase.Ended && T() < StartupWindowS)
            {
                startMs.Add(Time.unscaledDeltaTime * 1000f);
                startT.Add((float)T());
                startPhase.Add(state.ToString());
            }
            // indoors nothing past ~18 m can be seen through the opaque windows; outside the Low tier stops at 60 m
            if (rig != null) rig.SetFarClip(RoomAt(rig.Head.position) != "outside" ? 18f : (Quality.High ? 120f : 60f));
            if (readyPending && rig != null && !rig.IsMoving)
            {
                readyPending = false;
                if (state == UiState.Tutorial && CurrentStep == "ready")
                {
                    readyPanel.gameObject.SetActive(true);
                    PlaceInFront(readyPanel, 1.4f, -0.15f);
                    UiAnim.Pop(readyPanel);
                }
            }
            if (InputAdapter.Down(Cmd.VolumeUp)) ChangeVolume(0.1f);
            if (InputAdapter.Down(Cmd.VolumeDown)) ChangeVolume(-0.1f);

            switch (state)
            {
                case UiState.Briefing:
                    if (InputAdapter.CornerTapBegan())
                    {
                        cornerTaps = Time.unscaledTime - lastCornerTap < 0.6f ? cornerTaps + 1 : 1;
                        lastCornerTap = Time.unscaledTime;
                        if (cornerTaps >= 3) { cornerTaps = 0; ShowFacilitator(!facilitatorVisible); }
                    }
                    if (InputAdapter.Down(Cmd.Facilitator)) ShowFacilitator(!facilitatorVisible);
                    if (InputAdapter.Down(Cmd.ChooseMap)) SelectCondition(EvacuationSession.ConditionMap);
                    else if (InputAdapter.Down(Cmd.ChooseNoMap)) SelectCondition(EvacuationSession.ConditionNoMap);
                    else if (InputAdapter.Down(Cmd.Start) && pendingCondition != null) BeginSession(pendingCondition);
                    else if (InputAdapter.Down(Cmd.TimeUp)) ChangeTimeLimit(15f);
                    else if (InputAdapter.Down(Cmd.TimeDown)) ChangeTimeLimit(-15f);
                    else if (InputAdapter.Down(Cmd.Quit)) Application.Quit();
                    if (rig.Stereo != briefingStereo) { briefingStereo = rig.Stereo; UpdateBriefingText(); }
                    break;

                case UiState.Tutorial:
                    if (CurrentStep == "look_around")
                    {
                        float y = rig.HeadWorldYaw;
                        yawTravel += Mathf.Abs(Mathf.DeltaAngle(lastYaw, y));
                        lastYaw = y;
                        if (yawTravel > 120f || T() - stepStartedAt > 10.0) pendingStepComplete = true;
                    }
                    if (pendingStepComplete) { pendingStepComplete = false; CompleteStep(); }
                    CommonActiveInput();
                    break;

                case UiState.AlarmPending:
                    if (T() >= alarmPendingUntil) session.StartAlarm(T());
                    CommonActiveInput();
                    break;

                case UiState.Evacuation:
                    session.Advance(T());
                    if (state != UiState.Evacuation) break; // timeout just ended the session
                    double remaining = Math.Max(0, session.TimeLimitS - (T() - session.AlarmTime.Value));
                    if (showTimer) hud.SetTimerSeconds(remaining); else hud.SetTimer("");
                    hazards.timeRemaining = (float)remaining;
                    hud.SetSmokeEdge(Mathf.Clamp01(hazards.FogDensity / Mathf.Max(0.01f, hazards.maxFogDensity) * 1.4f));
                    if (recordFrameTimes)
                    {
                        frameMs.Add(Time.unscaledDeltaTime * 1000f);
                        frameT.Add(T() - session.AlarmTime.Value);
                        frameNode.Add(session.CurrentNode);
                    }
                    CommonActiveInput();
                    break;

                case UiState.Feedback:
                    if (feedbackShowAt > 0)
                    {
                        if (Time.unscaledTime >= feedbackShowAt) EnterFeedback(pendingEndReason);
                        break;
                    }
                    if (InputAdapter.Down(Cmd.Reset) || InputAdapter.Down(Cmd.Quit)) GoBriefing();
                    else if (InputAdapter.Down(Cmd.ToggleScore))
                    {
                        showScoreToParticipant = !showScoreToParticipant;
                        RenderFeedbackBody(lastEnded);
                    }
                    break;
            }

            if (session != null && !session.Ended && T() >= nextTraceAt) SampleTrace();
            hud.SetSuppressed(map.Visible);
            if (map.Visible)
            {
                if (state == UiState.Evacuation && session != null && session.AlarmTime.HasValue)
                {
                    double left = Math.Max(0, session.TimeLimitS - (T() - session.AlarmTime.Value));
                    map.SetTitleCountdown(showTimer ? left : -1);
                }
                else map.SetTitleCountdown(-1);
                map.UpdateYouAreHere(rig.transform.position, rig.HeadWorldYaw);
                if ((rig.transform.position - mapAnchorPos).sqrMagnitude > 0.25f)
                {
                    map.ShowAt(rig.Head, mapPractice);
                    mapAnchorPos = rig.transform.position;
                }
            }
        }

        EvacuationSession lastEnded;

        void CommonActiveInput()
        {
            if (session == null) return;
            if (InputAdapter.Down(Cmd.Map)) RequestMap(!session.MapOpen);
            if (InputAdapter.Down(Cmd.StayLow)) ToggleLow();
            if (InputAdapter.Down(Cmd.Quit)) QuitSession();
        }

        // ================================================================== logging helpers
        string NewSessionId()
        {
            var rnd = new System.Random();
            return sessionIdPrefix + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + rnd.Next(0x1000, 0xFFFF).ToString("X4");
        }

        void CloseLogger()
        {
            if (session != null) { lastEnded = session; session.Logged -= OnLogged; }
            if (logger != null) { logger.Dispose(); logger = null; }
        }

        void WriteFrameTimes()
        {
            perfSummary = "";
            if (recordFrameTimes && session != null && startMs.Count > 0)
            {
                var sp = Path.Combine(Application.persistentDataPath, "MM806_sessions", session.SessionId + "_startup_frames.csv");
                using (var w = new StreamWriter(sp, false, new UTF8Encoding(false)))
                {
                    w.Write("session_id,frame,t_s,dt_ms,state,stereo,platform\n");
                    for (int i = 0; i < startMs.Count; i++)
                        w.Write(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.000},{3:0.000},{4},{5},{6}\n",
                            session.SessionId, i, startT[i], startMs[i], startPhase[i], rig.Stereo ? 1 : 0, Application.platform));
                }
            }
            if (!recordFrameTimes || session == null || frameMs.Count < 10) return;
            var path = Path.Combine(Application.persistentDataPath, "MM806_sessions", session.SessionId + "_frames.csv");
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                w.Write("session_id,frame,t_alarm_s,dt_ms,node,stereo,platform\n");
                for (int i = 0; i < frameMs.Count; i++)
                    w.Write(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.000},{3:0.000},{4},{5},{6}\n",
                        session.SessionId, i, frameT[i], frameMs[i], frameNode[i], rig.Stereo ? 1 : 0, Application.platform));
            }
            var sorted = new List<float>(frameMs);
            sorted.Sort();
            float median = sorted[sorted.Count / 2];
            float p95 = sorted[Mathf.Min(sorted.Count - 1, Mathf.CeilToInt(sorted.Count * 0.95f) - 1)];
            perfSummary = string.Format(CultureInfo.InvariantCulture, "Frame time: median {0:0.0} ms, P95 {1:0.0} ms ({2} frames)", median, p95, frameMs.Count);
            Debug.Log("[MM806] " + perfSummary + " -> " + path);
        }

        void SampleTrace()
        {
            nextTraceAt = T() + TraceInterval;
            traceT.Add((float)T());
            var p = rig.Head.position;
            traceX.Add(p.x); traceZ.Add(p.z);
            traceYaw.Add(rig.HeadWorldYaw);
            tracePhase.Add(session.Phase == SessionPhase.Tutorial ? "tutorial" : "evacuation");
            traceNode.Add(session.CurrentNode);
        }

        void WriteTrace()
        {
            if (session == null || traceT.Count == 0) return;
            var path = Path.Combine(Application.persistentDataPath, "MM806_sessions", session.SessionId + "_trace.csv");
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                w.Write("session_id,t_s,phase,node,x,z,yaw_deg\n");
                for (int i = 0; i < traceT.Count; i++)
                    w.Write(string.Format(CultureInfo.InvariantCulture, "{0},{1:0.000},{2},{3},{4:0.000},{5:0.000},{6:0.0}\n",
                        session.SessionId, traceT[i], tracePhase[i], traceNode[i], traceX[i], traceZ[i], traceYaw[i]));
            }
        }

        /// <summary>
        /// Renders every effect, panel and marker once during loading (off-screen) so shaders and GPU state are
        /// created before the participant sees them; otherwise the first alarm frame hitches.
        /// </summary>
        void WarmUp()
        {
            var cam = new GameObject("WarmupCamera").AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = 90f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 80f;
            cam.cullingMask = ~(1 << 31);
            var rtMsaa = new RenderTexture(256, 256, 24) { antiAliasing = 2 };
            var rtPlain = new RenderTexture(256, 256, 24);

            hazards.SetWarmupVisible(true);
            belt.gameObject.SetActive(true);
            feedbackPanel.gameObject.SetActive(true);
            readyPanel.gameObject.SetActive(true);
            waitPanel.gameObject.SetActive(true);
            briefingPanel.gameObject.SetActive(true);
            map.ShowAt(rig.Head, false);
            foreach (var kv in house.markers) kv.Value.gameObject.SetActive(true);

            var seen = new HashSet<Material>();
            var renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            foreach (var r in renderers)
            {
                if (!r.enabled || r.sharedMaterial == null) continue;
                if (!seen.Add(r.sharedMaterial) && !(r is ParticleSystemRenderer)) continue;
                var b = r.bounds;
                cam.transform.position = b.center + new Vector3(0, 0.4f, -(b.extents.magnitude + 1f));
                cam.transform.LookAt(b.center);
                cam.targetTexture = rtMsaa; cam.Render();
                cam.targetTexture = rtPlain; cam.Render();
            }
            cam.targetTexture = null;

            hazards.SetWarmupVisible(false);
            map.Hide();
            foreach (var kv in house.markers) kv.Value.gameObject.SetActive(false);
            cam.targetTexture = null;
            Destroy(cam.gameObject);
            rtMsaa.Release(); rtPlain.Release();
            Destroy(rtMsaa); Destroy(rtPlain);
        }

        void OnDestroy() { CloseLogger(); }
        void OnApplicationQuit() { QuitSession(); CloseLogger(); }
    }
}
