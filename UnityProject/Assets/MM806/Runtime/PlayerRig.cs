// Seated / stand-in-place viewpoint. Desktop: right-mouse look, Q/E snap turn.
// Phone: gyroscope head tracking with side-by-side stereo cameras for a Cardboard-style viewer.
// The built-in stereo has no lens-distortion correction; when the target headset is confirmed,
// the Google Cardboard XR plugin can replace it without touching the scene logic (see README).
using System.Collections;
using UnityEngine;

namespace MM806.Runtime
{
    public class PlayerRig : MonoBehaviour
    {
        public float eyeHeight = 1.45f;     // seated-friendly; adjustable in the inspector
        public float ipd = 0.064f;
        public float fadeSeconds = 0.18f;
        public bool faceTravelDirection = true;
        public float gyroRollFixDeg = 0f;   // device check item: set if the horizon is rotated on the phone

        public Transform Head { get; private set; }
        public bool Stereo { get; private set; }

        Camera mono, left, right;
        float yaw, pitch;                  // desktop look
        Renderer fade;
        Quaternion gyroRecenter = Quaternion.identity;
        bool gyro;

        public void Build(MaterialLibrary lib)
        {
            Head = new GameObject("Head").transform;
            Head.SetParent(transform, false);
            Head.localPosition = new Vector3(0, eyeHeight, 0);

            mono = MakeCamera("MonoCamera", Vector3.zero, new Rect(0, 0, 1, 1));
            left = MakeCamera("LeftEye", new Vector3(-ipd / 2, 0, 0), new Rect(0, 0, 0.5f, 1));
            right = MakeCamera("RightEye", new Vector3(ipd / 2, 0, 0), new Rect(0.5f, 0, 0.5f, 1));
            mono.gameObject.AddComponent<AudioListener>();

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

        Camera MakeCamera(string name, Vector3 offset, Rect rect)
        {
            var go = new GameObject(name);
            go.transform.SetParent(Head, false);
            go.transform.localPosition = offset;
            var c = go.AddComponent<Camera>();
            c.rect = rect;
            c.nearClipPlane = 0.05f;
            c.farClipPlane = 120f;
            c.clearFlags = CameraClearFlags.Skybox;
            return c;
        }

        public void SetStereo(bool on)
        {
            Stereo = on;
            mono.enabled = !on;
            left.enabled = on;
            right.enabled = on;
            left.fieldOfView = right.fieldOfView = 85f;
            mono.fieldOfView = 70f;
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
            ApplyHead();
        }
    }
}
