// Seated / stand-in-place viewpoint. Desktop: right-mouse look, Q/E snap turn.
// Phone: gyroscope head tracking with two eye cameras for a Cardboard-style viewer. In stereo the
// eyes render to textures that StereoCompositor draws as two pre-distorted circular lenses
// (desktop V uses the same path). Stereo lens keys: , . separation, ; ' distortion, 0 reset.
using System.Collections;
using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MM806.Runtime
{
    public class PlayerRig : MonoBehaviour
    {
        public float eyeHeight = 1.45f;     // seated-friendly; adjustable in the inspector
        public float ipd = 0.064f;
        public float fadeSeconds = 0.18f;
        public bool faceTravelDirection = true;
        public float gyroRollFixDeg = 0f;   // device check item: set if the horizon is rotated on the phone
        public float stereoFov = 85f;       // vertical field of view of each eye texture
        public float monoFov = 70f;
        public float separationStep = 0.005f;   // fraction of screen width per key press
        public float distortionStep = 0.02f;    // k1 change per key press (k2 follows)
        [Header("Motion")]
        public bool smoothMove = true;          // false: the old fade-out / jump / fade-in teleport
        public float moveSeconds = 0.25f;       // smooth teleport glide (ease-out: fast, then slow)
        public float turnDimSeconds = 0.08f;    // brief dim that hides the end-of-move snap turn
        public float crouchEyeHeight = 0.9f;    // STAY LOW eye height
        public float crouchSeconds = 0.3f;

        /// <summary>True while a smooth or fade teleport is in progress.</summary>
        public bool IsMoving { get; private set; }
        /// <summary>True when STAY LOW is on (the head is at or moving to crouchEyeHeight).</summary>
        public bool IsLow { get; private set; }

        public Transform Head { get; private set; }
        public bool Stereo { get; private set; }
        /// <summary>The camera that defines the current view: mono, or the left eye in stereo.</summary>
        public Camera ActiveCamera { get { return Stereo ? left : mono; } }
        /// <summary>Lens compositor (separation / distortion controls).</summary>
        public StereoCompositor Lens { get { return lens; } }

        Camera mono, left, right;
        StereoCompositor lens;
        float yaw, pitch;                  // desktop look
        Renderer fade;
        Quaternion gyroRecenter = Quaternion.identity;
        bool gyro;

        // smooth teleport state (Update-driven, no coroutine)
        enum MovePhase { None, Glide, TurnDim }
        MovePhase phase;
        float phaseT;
        Vector3 moveFrom, moveTo;
        float pendingYaw;
        bool hasPendingYaw, turnApplied;
        Renderer tunnel;
        float tunnelAlpha = -1f, fadeAlpha = -1f;
        const float TunnelPeak = 0.92f;

        // head height and recoil
        float lowK;                 // 0 standing .. 1 low (eased with InOutSine)
        float recoilT = -1f;        // < 0: idle
        const float RecoilBack = 0.06f, RecoilOut = 0.12f, RecoilIn = 0.25f;

        public void Build(MaterialLibrary lib)
        {
            Head = new GameObject("Head").transform;
            Head.SetParent(transform, false);
            Head.localPosition = new Vector3(0, eyeHeight, 0);

            mono = MakeCamera("MonoCamera", Vector3.zero);
            left = MakeCamera("LeftEye", new Vector3(-ipd / 2, 0, 0));
            right = MakeCamera("RightEye", new Vector3(ipd / 2, 0, 0));
            left.depth = right.depth = -10f;   // eye textures render before the lens compositor
            left.allowHDR = right.allowHDR = false;
            mono.gameObject.AddComponent<AudioListener>();
            lens = StereoCompositor.Create(left, right);
            lens.AttachMono(mono);

            var f = MaterialLibrary.CreateQuad();
            f.name = "Fade";
            Destroy(f.GetComponent<Collider>());
            f.transform.SetParent(Head, false);
            f.transform.localPosition = new Vector3(0, 0, 0.12f);
            f.transform.localScale = new Vector3(1, 1, 1);
            fade = f.GetComponent<Renderer>();
            fade.sharedMaterial = lib.overlay;
            MaterialLibrary.SetColor(fade, new Color(0, 0, 0, 0));
            fade.enabled = false;
            fade.sortingOrder = 1000;

            // tunnel vignette for smooth moves: a black ring with a clear centre, 1 m in front of the
            // head so both eye cameras see it at a comfortable, fusable depth (stereo-safe)
            var ringMesh = EdgeRingMesh.Build("MM806_TunnelRing", 0.34f, 0.8f, 4f);
            tunnel = EdgeRingMesh.Create(Head, "TunnelVignette", ringMesh, 1f, 990);

            bool mobile = Application.isMobilePlatform;
            SetStereo(mobile);
            if (mobile)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
                Screen.orientation = ScreenOrientation.LandscapeLeft;
                InputAdapter.EnableGyro();
                gyro = InputAdapter.HasGyro();
            }
        }

        /// <summary>Far clip for all eye cameras (indoors the exterior beyond the walls is never visible).</summary>
        public void SetFarClip(float far)
        {
            foreach (var c in new[] { mono, left, right })
                if (c != null && !Mathf.Approximately(c.farClipPlane, far)) c.farClipPlane = far;
        }

        Camera MakeCamera(string name, Vector3 offset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Head, false);
            go.transform.localPosition = offset;
            var c = go.AddComponent<Camera>();
            c.rect = new Rect(0, 0, 1, 1);
            c.cullingMask &= ~StereoCompositor.CullMask;
            c.enabled = false;
            c.nearClipPlane = 0.05f;
            c.farClipPlane = 120f;
            c.clearFlags = CameraClearFlags.Skybox;
            return c;
        }

        public void SetStereo(bool on)
        {
            Stereo = on;
            left.fieldOfView = right.fieldOfView = stereoFov;
            mono.fieldOfView = monoFov;
            if (on)
            {
                lens.SetActive(true);          // assigns the eye textures before the eyes render
                left.enabled = right.enabled = true;
                mono.enabled = false;
            }
            else
            {
                mono.enabled = true;
                left.enabled = right.enabled = false;
                lens.SetActive(false);
            }
        }

        void OnDestroy()
        {
            if (lens != null) Destroy(lens.gameObject);
        }

        public void ToggleStereo() { SetStereo(!Stereo); }

        public float HeadWorldYaw { get { return Head.eulerAngles.y; } }

        // desktop look angles relative to the body (used by the recorded demo to turn the head smoothly)
        public float LookYaw { get { return yaw; } }
        public float LookPitch { get { return pitch; } }
        public void SetLook(float localYaw, float localPitch) { yaw = localYaw; pitch = Mathf.Clamp(localPitch, -80f, 80f); }

        /// <summary>Turns the body so that the current gaze direction becomes the given yaw.</summary>
        public void FaceYaw(float worldYaw)
        {
            float delta = Mathf.DeltaAngle(HeadWorldYaw, worldYaw);
            transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y + delta, 0);
        }

        public void Recenter()
        {
            if (gyro) gyroRecenter = Quaternion.Euler(0, -RawGyro().eulerAngles.y, 0);
            yaw = 0; pitch = 0;
        }

        public void PlaceAt(Vector3 floorPos, float worldYaw)
        {
            CancelMove();
            transform.position = floorPos;
            yaw = 0; pitch = 0;
            if (gyro) Recenter();
            ApplyHead();
            FaceYaw(worldYaw);
        }

        public void SetSmoothMove(bool on) { smoothMove = on; }

        public void TeleportTo(Vector3 floorPos)
        {
            CancelMove();
            IsMoving = true;
            if (!smoothMove) { StartCoroutine(FadeMove(floorPos)); return; }
            moveFrom = transform.position;
            moveTo = floorPos;
            hasPendingYaw = false;
            if (faceTravelDirection)
            {
                Vector3 dir = floorPos - moveFrom;
                dir.y = 0;
                if (dir.sqrMagnitude > 0.01f) { pendingYaw = Quaternion.LookRotation(dir).eulerAngles.y; hasPendingYaw = true; }
            }
            phase = MovePhase.Glide;
            phaseT = 0f;
        }

        /// <summary>Stops any teleport in progress where it is (a new glide starts from the current
        /// position, PlaceAt overwrites it) and clears the fade and tunnel.</summary>
        void CancelMove()
        {
            StopAllCoroutines();
            phase = MovePhase.None;
            IsMoving = false;
            SetTunnel(0f);
            SetFade(0f);
        }

        void SetTunnel(float a)
        {
            if (tunnel == null || Mathf.Approximately(a, tunnelAlpha)) return;
            tunnelAlpha = a;
            tunnel.enabled = a > 0.001f;
            if (tunnel.enabled) MaterialLibrary.SetColor(tunnel, new Color(0f, 0f, 0f, a));
        }

        void SetFade(float a)
        {
            if (fade == null || Mathf.Approximately(a, fadeAlpha)) return;
            fadeAlpha = a;
            fade.enabled = a > 0.001f;
            if (fade.enabled) MaterialLibrary.SetColor(fade, new Color(0f, 0f, 0f, a));
        }

        void UpdateMove(float dt)
        {
            if (phase == MovePhase.None) return;
            phaseT += dt;
            if (phase == MovePhase.Glide)
            {
                float k = Mathf.Clamp01(phaseT / Mathf.Max(0.01f, moveSeconds));
                transform.position = Vector3.LerpUnclamped(moveFrom, moveTo, Ease.OutCubic(k));
                // tunnel: quick in (first 25 %), hold, out over the last 35 %
                float a = Mathf.Min(Mathf.Clamp01(k / 0.25f), Mathf.Clamp01((1f - k) / 0.35f));
                SetTunnel(TunnelPeak * Ease.OutSine(a));
                if (k >= 1f)
                {
                    transform.position = moveTo;
                    SetTunnel(0f);
                    if (hasPendingYaw && Mathf.Abs(Mathf.DeltaAngle(HeadWorldYaw, pendingYaw)) > 1f)
                    {
                        phase = MovePhase.TurnDim;
                        phaseT = 0f;
                        turnApplied = false;
                    }
                    else { phase = MovePhase.None; IsMoving = false; }
                }
                return;
            }
            // TurnDim: dim in for half the time, snap-turn at the darkest point, dim out
            float half = Mathf.Max(0.01f, turnDimSeconds * 0.5f);
            if (!turnApplied && phaseT >= half) { FaceYaw(pendingYaw); turnApplied = true; }
            float d = phaseT < half ? phaseT / half : 1f - (phaseT - half) / half;
            SetFade(0.85f * Mathf.Clamp01(d));
            if (phaseT >= 2f * half)
            {
                if (!turnApplied) FaceYaw(pendingYaw);
                SetFade(0f);
                phase = MovePhase.None;
                IsMoving = false;
            }
        }

        // ---- STAY LOW and recoil -------------------------------------------------------

        /// <summary>Lowers the eyes to crouchEyeHeight (or back to eyeHeight) over 0.3 s.</summary>
        public void SetLow(bool low) { IsLow = low; }

        /// <summary>Small head pull-back (6 cm in 0.12 s, back in 0.25 s) without any rotation.</summary>
        public void Recoil() { recoilT = 0f; }

        void UpdateHeadPosition(float dt)
        {
            float step = dt / Mathf.Max(0.01f, crouchSeconds);
            lowK = Mathf.MoveTowards(lowK, IsLow ? 1f : 0f, step);
            float y = Mathf.Lerp(eyeHeight, crouchEyeHeight, Ease.InOutSine(lowK));
            Vector3 offset = Vector3.zero;
            if (recoilT >= 0f)
            {
                recoilT += dt;
                float amount;
                if (recoilT < RecoilOut) amount = Ease.OutCubic(recoilT / RecoilOut);
                else if (recoilT < RecoilOut + RecoilIn) amount = 1f - Ease.InOutSine((recoilT - RecoilOut) / RecoilIn);
                else { amount = 0f; recoilT = -1f; }
                // back along the horizontal gaze direction, in rig space
                Vector3 f = Head.localRotation * Vector3.forward;
                f.y = 0f;
                if (f.sqrMagnitude > 1e-4f) offset = -f.normalized * (RecoilBack * amount);
            }
            Head.localPosition = new Vector3(offset.x, y, offset.z);
        }

        IEnumerator FadeMove(Vector3 floorPos)
        {
            fade.enabled = true;
            fadeAlpha = -1f;
            for (float t = 0; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                MaterialLibrary.SetColor(fade, new Color(0, 0, 0, t / fadeSeconds));
                yield return null;
            }
            Vector3 from = transform.position;
            transform.position = floorPos;
            if (faceTravelDirection)
            {
                Vector3 dir = floorPos - from;
                dir.y = 0;
                if (dir.sqrMagnitude > 0.01f) FaceYaw(Quaternion.LookRotation(dir).eulerAngles.y);
            }
            for (float t = 0; t < fadeSeconds; t += Time.unscaledDeltaTime)
            {
                MaterialLibrary.SetColor(fade, new Color(0, 0, 0, 1 - t / fadeSeconds));
                yield return null;
            }
            fade.enabled = false;
            fadeAlpha = 0f;
            IsMoving = false;
        }

        Quaternion RawGyro()
        {
            return InputAdapter.GyroAttitude() * Quaternion.Euler(0, 0, gyroRollFixDeg);
        }

        void ApplyHead()
        {
            if (gyro) Head.localRotation = gyroRecenter * RawGyro();
            else Head.localRotation = Quaternion.Euler(pitch, yaw, 0);
        }

        void Update()
        {
            if (Head == null) return;
            if (!gyro)
            {
                Vector2 d = InputAdapter.LookDelta();
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -80f, 80f);
            }
            if (InputAdapter.Down(Cmd.TurnLeft)) transform.Rotate(0, -30f, 0);
            if (InputAdapter.Down(Cmd.TurnRight)) transform.Rotate(0, 30f, 0);
            if (InputAdapter.Down(Cmd.Recenter)) Recenter();
            if (InputAdapter.Down(Cmd.ToggleStereo)) ToggleStereo();
            UpdateTouchButtons();
            if (Stereo) LensKeys();
            ApplyHead();
            float dt = Time.unscaledDeltaTime;
            UpdateMove(dt);
            UpdateHeadPosition(dt);
        }

        // ---- phone on-screen buttons -------------------------------------------------------
        // For holding the phone in the hand: Recenter (top-right corner) resets the gyro yaw to the current
        // heading; the view button (bottom-right corner) switches between the two-lens VR view and a single
        // first-person view. In VR they shrink until they sit outside the right lens circle, so they never
        // show inside the headset. Taps are hit-tested here (not by IMGUI) and never count as Confirm.
        public bool showTouchButtons = true;
        Rect recenterButton, viewButton;                 // screen pixels, origin bottom left
        readonly Rect[] buttonRects = new Rect[2];
        static readonly Rect[] NoButtons = new Rect[0];
        GUIStyle touchStyle;

        void UpdateTouchButtons()
        {
            if (!showTouchButtons || !Application.isMobilePlatform)
            {
                InputAdapter.TouchButtons = NoButtons;
                return;
            }
            float w = Screen.width, h = Screen.height;
            float margin = 0.035f * h, size = 0.2f * h;
            if (Stereo && lens != null)
            {
                Vector2 c; float r;
                lens.RightLensScreenCircle(out c, out r);
                r += 0.01f * h;                           // small gap to the lens rim
                while (size > 0.08f * h && !(Clear(Corner(w, h, margin, size, true), c, r)
                                             && Clear(Corner(w, h, margin, size, false), c, r)))
                    size -= 0.005f * h;
            }
            recenterButton = buttonRects[0] = Corner(w, h, margin, size, true);
            viewButton = buttonRects[1] = Corner(w, h, margin, size, false);
            InputAdapter.TouchButtons = buttonRects;
            if (InputAdapter.TapBeganIn(recenterButton)) Recenter();
            else if (InputAdapter.TapBeganIn(viewButton)) ToggleStereo();
        }

        static Rect Corner(float w, float h, float margin, float size, bool top)
        {
            return new Rect(w - margin - size, top ? h - margin - size : margin, size, size);
        }

        /// <summary>True when no point of the rect lies inside the circle.</summary>
        static bool Clear(Rect rect, Vector2 c, float r)
        {
            float dx = Mathf.Clamp(c.x, rect.xMin, rect.xMax) - c.x;
            float dy = Mathf.Clamp(c.y, rect.yMin, rect.yMax) - c.y;
            return dx * dx + dy * dy >= r * r;
        }

        void OnGUI()
        {
            if (InputAdapter.TouchButtons.Length == 0 || Event.current.type != EventType.Repaint) return;
            if (touchStyle == null)
            {
                touchStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                touchStyle.normal.textColor = Color.white;
            }
            touchStyle.fontSize = Mathf.RoundToInt(recenterButton.height * 0.17f);
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            GUI.Box(ToGui(recenterButton), "Recenter", touchStyle);
            GUI.Box(ToGui(viewButton), Stereo ? "1st\nperson" : "VR\nview", touchStyle);
            GUI.color = old;
        }

        static Rect ToGui(Rect r) { return new Rect(r.x, Screen.height - r.yMax, r.width, r.height); }

        void LensKeys()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Comma)) lens.AdjustSeparation(-separationStep);
            if (Input.GetKeyDown(KeyCode.Period)) lens.AdjustSeparation(separationStep);
            if (Input.GetKeyDown(KeyCode.Semicolon)) lens.AdjustDistortion(-distortionStep);
            if (Input.GetKeyDown(KeyCode.Quote)) lens.AdjustDistortion(distortionStep);
            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)) lens.ResetLens();
#elif ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return;
            if (k.commaKey.wasPressedThisFrame) lens.AdjustSeparation(-separationStep);
            if (k.periodKey.wasPressedThisFrame) lens.AdjustSeparation(separationStep);
            if (k.semicolonKey.wasPressedThisFrame) lens.AdjustDistortion(-distortionStep);
            if (k.quoteKey.wasPressedThisFrame) lens.AdjustDistortion(distortionStep);
            if (k.digit0Key.wasPressedThisFrame || k.numpad0Key.wasPressedThisFrame) lens.ResetLens();
#endif
        }
    }
}
