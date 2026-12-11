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
            transform.position = floorPos;
            yaw = 0; pitch = 0;
            if (gyro) Recenter();
            ApplyHead();
            FaceYaw(worldYaw);
        }

        public void TeleportTo(Vector3 floorPos)
        {
            StopAllCoroutines();
            StartCoroutine(FadeMove(floorPos));
        }

        IEnumerator FadeMove(Vector3 floorPos)
        {
            fade.enabled = true;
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
            if (Stereo) LensKeys();
            ApplyHead();
        }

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
