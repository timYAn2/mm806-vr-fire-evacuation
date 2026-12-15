// Cardboard-style "two circular lenses" view for the built-in stereo mode.
// Each eye camera renders into its own RenderTexture; an orthographic camera far below the house
// (layer 31 only) draws two pre-distorted polar meshes that sample those textures. The mesh UVs
// carry a radial barrel pre-distortion (k1, k2) that counteracts the viewer's pincushion lenses,
// and the outer ring has alpha 0 so each circle fades to black. Outside the circles is pure black.
// Lens parameters are saved in PlayerPrefs ("MM806.lens.*"). Meshes and textures are rebuilt only
// when a parameter or the screen size changes, so there are no per-frame allocations.
// Colour grade (Quality.High only): the same shader applies a cheap filmic curve (normalised ACES
// fit), a little contrast and a mild warm tint. In mono (desktop) view the mono camera renders into
// a screen-size texture that this compositor draws full-screen through the shader, with a soft
// vignette; with the grade off (or Quality Low) the mono camera renders straight to the screen.
using UnityEngine;
using UnityEngine.Rendering;

namespace MM806.Runtime
{
    public class StereoCompositor : MonoBehaviour
    {
        public const int Layer = 31;
        public const int CullMask = 1 << Layer;

        public const float DefaultSeparation = 0.5f;      // lens centre distance, fraction of screen width
        public const float DefaultRadius = 0.48f;         // lens radius, fraction of screen height
        public const float DefaultK1 = 0.22f;
        public const float DefaultK2 = 0.24f;
        public const float DefaultVerticalOffset = 0f;    // fraction of screen height, + = up

        const string Prefix = "MM806.lens.";
        const int Rings = 40;      // radial vertex rings (the last one is the transparent rim)
        const int Segments = 72;   // vertices per ring
        const float Feather = 0.03f;

        public float lensSeparation = DefaultSeparation;
        public float lensRadius = DefaultRadius;
        public float k1 = DefaultK1;
        public float k2 = DefaultK2;
        public float verticalOffset = DefaultVerticalOffset;
        public float renderScale = 1f;

        [Header("Colour grade (Quality.High)")]
        public float gradeExposure = 1.1f;   // pre-curve exposure, keeps midtones from crushing
        public float toneMix = 0.6f;         // how much of the filmic curve is blended in
        public float contrast = 1.06f;       // around mid grey, in perceptual space
        public float warmth = 0.035f;        // + red / - blue tint
        public float monoVignette = 0.35f;   // mono view only; stereo lenses already have a round rim

        Camera cam, leftEye, rightEye;
        RenderTexture leftRT, rightRT;
        Mesh leftMesh, rightMesh;
        Material leftMat, rightMat;
        Renderer leftRenderer, rightRenderer;
        Vector3[] verts;
        Vector2[] uvs;
        Color32[] colors;
        int[] tris;
        int screenW, screenH;
        bool active;

        // mono graded path
        Camera monoCam;
        bool monoCamHdr;
        RenderTexture monoRT;
        Mesh monoMesh;
        Material monoMat;
        Renderer monoRenderer;
        int monoW, monoH;
        bool monoGraded;
        bool gradeEnabled = true;

        static readonly int GradeId = Shader.PropertyToID("_Grade");
        static readonly int VignetteId = Shader.PropertyToID("_Vignette");
        static readonly int ExposureId = Shader.PropertyToID("_Exposure");
        static readonly int ToneMixId = Shader.PropertyToID("_ToneMix");
        static readonly int ContrastId = Shader.PropertyToID("_Contrast");
        static readonly int WarmthId = Shader.PropertyToID("_Warmth");

        public Camera CompositorCamera { get { return cam; } }
        public bool Active { get { return active; } }
        /// <summary>True when the colour grade is applied (grade enabled and Quality.High).</summary>
        public bool GradeActive { get { return gradeEnabled && Quality.High; } }
        /// <summary>True when the mono view is going through the graded full-screen pass.</summary>
        public bool MonoGraded { get { return monoGraded; } }

        /// <summary>Manual grade toggle (it is also off whenever Quality.High is false).</summary>
        public void SetGrade(bool on)
        {
            gradeEnabled = on;
            RefreshGrade();
        }

        /// <summary>Registers the mono (desktop) camera so the graded mono path can be used.</summary>
        public void AttachMono(Camera mono)
        {
            monoCam = mono;
            if (mono != null) monoCamHdr = mono.allowHDR;
            RefreshGrade();
        }

        public static StereoCompositor Create(Camera left, Camera right)
        {
            var go = new GameObject("StereoCompositor");
            go.transform.position = new Vector3(0f, -1000f, 0f);
            go.transform.rotation = Quaternion.identity;
            var c = go.AddComponent<StereoCompositor>();
            c.Init(left, right);
            return c;
        }

        void Init(Camera left, Camera right)
        {
            leftEye = left;
            rightEye = right;

            cam = gameObject.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 1f;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 5f;
            cam.cullingMask = CullMask;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.depth = 10f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            cam.enabled = false;

            var shader = Shader.Find("MM806/LensComposite");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            leftMat = new Material(shader) { name = "MM806_LensLeft_runtime" };
            rightMat = new Material(shader) { name = "MM806_LensRight_runtime" };

            verts = new Vector3[(Rings + 1) * Segments];
            uvs = new Vector2[verts.Length];
            colors = new Color32[verts.Length];
            tris = new int[Rings * Segments * 6];
            int t = 0;
            for (int i = 0; i < Rings; i++)
                for (int j = 0; j < Segments; j++)
                {
                    int j1 = (j + 1) % Segments;
                    int a = i * Segments + j, b = i * Segments + j1;
                    int c = (i + 1) * Segments + j, d = (i + 1) * Segments + j1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }

            monoMat = new Material(shader) { name = "MM806_LensMono_runtime" };

            leftMesh = MakeLens("LeftLens", leftMat, out leftRenderer);
            rightMesh = MakeLens("RightLens", rightMat, out rightRenderer);
            monoMesh = MakeLens("MonoFullscreen", monoMat, out monoRenderer);

            Load();
            RebuildMeshes();
            Quality.Changed += RefreshGrade;
            RefreshGrade();
        }

        Mesh MakeLens(string name, Material mat, out Renderer r)
        {
            var go = new GameObject(name);
            go.layer = Layer;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 1f);
            var mesh = new Mesh { name = name };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false;
            r = mr;
            return mesh;
        }

        /// <summary>Turns the lens view on (allocates eye textures) or off (releases them).</summary>
        public void SetActive(bool on)
        {
            active = on;
            if (cam == null) return;
            cam.enabled = on;
            leftRenderer.enabled = on;
            rightRenderer.enabled = on;
            if (on) { SetMonoGraded(false); RebuildAll(); }
            else { ReleaseTargets(); UpdateMonoPath(); }
        }

        void LateUpdate()
        {
            if (active)
            {
                if (Screen.width != screenW || Screen.height != screenH) RebuildAll();
            }
            else if (monoGraded && (Screen.width != monoW || Screen.height != monoH)) CreateMonoTarget();
        }

        // ---- colour grade and mono path -------------------------------------------------

        void RefreshGrade()
        {
            if (leftMat == null) return;
            // Low tier renders each eye at 75 % resolution (fill rate on phones); the lens pass upsamples it
            float scale = Quality.High ? 1f : 0.75f;
            if (!Mathf.Approximately(scale, renderScale)) { renderScale = scale; if (screenW > 0) CreateTargets(); }
            PushGrade(leftMat, 0f);
            PushGrade(rightMat, 0f);
            PushGrade(monoMat, monoVignette);
            UpdateMonoPath();
        }

        void OnValidate()
        {
            if (Application.isPlaying) RefreshGrade();
        }

        void PushGrade(Material m, float vignette)
        {
            if (m == null) return;
            bool on = GradeActive;
            m.SetFloat(GradeId, on ? 1f : 0f);
            m.SetFloat(VignetteId, on ? Mathf.Clamp01(vignette) : 0f);
            m.SetFloat(ExposureId, gradeExposure);
            m.SetFloat(ToneMixId, Mathf.Clamp01(toneMix));
            m.SetFloat(ContrastId, contrast);
            m.SetFloat(WarmthId, warmth);
        }

        void UpdateMonoPath()
        {
            SetMonoGraded(!active && monoCam != null && GradeActive);
        }

        void SetMonoGraded(bool on)
        {
            if (cam == null) return;
            if (on == monoGraded)
            {
                if (on && monoRT == null) CreateMonoTarget();
                if (on) { monoRenderer.enabled = true; cam.enabled = true; }   // SetActive(false) may have just disabled the camera
                return;
            }
            monoGraded = on;
            if (on)
            {
                monoCamHdr = monoCam.allowHDR;
                monoCam.allowHDR = false;   // LDR target: skip the HDR intermediate buffer
                CreateMonoTarget();
                monoRenderer.enabled = true;
                cam.enabled = true;
            }
            else
            {
                ReleaseMonoTarget();
                if (monoRenderer != null) monoRenderer.enabled = false;
                cam.enabled = active;
            }
        }

        void CreateMonoTarget()
        {
            ReleaseMonoRT();
            monoW = Screen.width;
            monoH = Screen.height;
            monoRT = MakeTarget("MonoGradeRT", Mathf.Max(16, monoW), Mathf.Max(16, monoH));
            int aa = QualitySettings.antiAliasing;
            if (aa > 1 && monoRT.antiAliasing != aa)
            {
                monoRT.Release();
                monoRT.antiAliasing = aa;
                monoRT.Create();
            }
            monoCam.targetTexture = monoRT;
            monoMat.mainTexture = monoRT;
            BuildFullscreen();
        }

        void ReleaseMonoRT()
        {
            if (monoCam != null && monoCam.targetTexture == monoRT) monoCam.targetTexture = null;
            if (monoMat != null) monoMat.mainTexture = null;
            Free(ref monoRT);
        }

        void ReleaseMonoTarget()
        {
            ReleaseMonoRT();
            if (monoCam != null)
            {
                monoCam.targetTexture = null;
                monoCam.allowHDR = monoCamHdr;
            }
            monoW = monoH = 0;
        }

        void BuildFullscreen()
        {
            float sw = Screen.width, sh = Screen.height;
            if (monoMesh == null || sw < 1f || sh < 1f) return;
            float aspect = sw / sh;
            monoMesh.Clear();
            monoMesh.vertices = new[] { new Vector3(-aspect, -1f, 0f), new Vector3(aspect, -1f, 0f), new Vector3(aspect, 1f, 0f), new Vector3(-aspect, 1f, 0f) };
            monoMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            var w = new Color32(255, 255, 255, 255);
            monoMesh.colors32 = new[] { w, w, w, w };
            monoMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            monoMesh.RecalculateBounds();
        }

        void RebuildAll()
        {
            CreateTargets();
            RebuildMeshes();
        }

        void CreateTargets()
        {
            ReleaseTargets();
            screenW = Screen.width;
            screenH = Screen.height;
            int w = Mathf.Max(16, Mathf.RoundToInt(screenW * 0.5f * renderScale));
            int h = Mathf.Max(16, Mathf.RoundToInt(screenH * renderScale));
            leftRT = MakeTarget("LeftEyeRT", w, h);
            rightRT = MakeTarget("RightEyeRT", w, h);
            leftEye.targetTexture = leftRT;
            rightEye.targetTexture = rightRT;
            leftMat.mainTexture = leftRT;
            rightMat.mainTexture = rightRT;
        }

        static RenderTexture MakeTarget(string name, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                name = name,
                antiAliasing = 2,
                useMipMap = false,
                autoGenerateMips = false,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            rt.Create();
            return rt;
        }

        void ReleaseTargets()
        {
            if (leftEye != null) leftEye.targetTexture = null;
            if (rightEye != null) rightEye.targetTexture = null;
            if (leftMat != null) leftMat.mainTexture = null;
            if (rightMat != null) rightMat.mainTexture = null;
            Free(ref leftRT);
            Free(ref rightRT);
            screenW = screenH = 0;
        }

        static void Free(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        void OnDestroy()
        {
            Quality.Changed -= RefreshGrade;
            ReleaseTargets();
            ReleaseMonoTarget();
            if (monoMesh != null) Destroy(monoMesh);
            if (monoMat != null) Destroy(monoMat);
            if (leftMesh != null) Destroy(leftMesh);
            if (rightMesh != null) Destroy(rightMesh);
            if (leftMat != null) Destroy(leftMat);
            if (rightMat != null) Destroy(rightMat);
        }

        // ---- lens geometry -------------------------------------------------------------

        void RebuildMeshes()
        {
            if (leftMesh == null) return;
            float sw = Screen.width, sh = Screen.height;
            if (sw < 1f || sh < 1f) return;
            float aspect = sw / sh;                 // ortho size 1: x spans [-aspect, aspect], y spans [-1, 1]
            float rtAspect = 0.5f * aspect;         // eye texture is half the screen width
            float cx, cy, radius;
            Layout(aspect, out cx, out cy, out radius);
            BuildLens(leftMesh, -cx, cy, radius, rtAspect);
            BuildLens(rightMesh, cx, cy, radius, rtAspect);
        }

        /// <summary>Right lens centre (cx, cy) and radius in ortho units (y spans [-1, 1]).</summary>
        void Layout(float aspect, out float cx, out float cy, out float radius)
        {
            cx = lensSeparation * aspect;           // half the centre distance
            radius = Mathf.Min(2f * lensRadius, cx, (1f - lensSeparation) * aspect);
            cy = 2f * verticalOffset;
        }

        /// <summary>The right lens circle in screen pixels (origin bottom left), used to keep the phone's
        /// on-screen buttons outside what the headset shows.</summary>
        public void RightLensScreenCircle(out Vector2 centre, out float radius)
        {
            float sw = Screen.width, sh = Mathf.Max(1f, Screen.height);
            float cx, cy, r;
            Layout(sw / sh, out cx, out cy, out r);
            float px = 0.5f * sh;                   // pixels per ortho unit (ortho size 1)
            centre = new Vector2(0.5f * sw + cx * px, 0.5f * sh + cy * px);
            radius = r * px;
        }

        void BuildLens(Mesh mesh, float cx, float cy, float radius, float rtAspect)
        {
            // scale so the rim of the circle samples the edge of the eye texture's shorter side
            float edge = 1f + k1 + k2;
            float s = 0.5f * Mathf.Min(1f, rtAspect) / edge;
            float sx = s / rtAspect;
            var white = new Color32(255, 255, 255, 255);
            var clear = new Color32(255, 255, 255, 0);
            for (int i = 0; i <= Rings; i++)
            {
                float r = i < Rings ? (1f - Feather) * i / (Rings - 1) : 1f;
                float r2 = r * r;
                float f = r * (1f + k1 * r2 + k2 * r2 * r2);
                for (int j = 0; j < Segments; j++)
                {
                    float ang = 2f * Mathf.PI * j / Segments;
                    float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    int v = i * Segments + j;
                    verts[v] = new Vector3(cx + c * r * radius, cy + sn * r * radius, 0f);
                    uvs[v] = new Vector2(0.5f + c * f * sx, 0.5f + sn * f * s);
                    colors[v] = i < Rings ? white : clear;
                }
            }
            mesh.Clear();
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors32 = colors;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
        }

        // ---- parameters ----------------------------------------------------------------

        public void AdjustSeparation(float delta)
        {
            lensSeparation += delta;
            Changed();
        }

        /// <summary>Changes the distortion strength; k2 follows k1 in the default ratio.</summary>
        public void AdjustDistortion(float delta)
        {
            k1 += delta;
            k2 += delta * (DefaultK2 / DefaultK1);
            Changed();
        }

        public void AdjustRadius(float delta)
        {
            lensRadius += delta;
            Changed();
        }

        public void AdjustVerticalOffset(float delta)
        {
            verticalOffset += delta;
            Changed();
        }

        public void SetLens(float separation, float radius, float newK1, float newK2, float vOffset)
        {
            lensSeparation = separation;
            lensRadius = radius;
            k1 = newK1;
            k2 = newK2;
            verticalOffset = vOffset;
            Changed();
        }

        /// <summary>Lens centre distance as a fraction of screen width for ~63 mm viewer lenses,
        /// from Screen.dpi; falls back to DefaultSeparation when the dpi is unknown (desktop).</summary>
        public static float PhysicalSeparation()
        {
            float dpi = Screen.dpi;
            int w = Mathf.Max(Screen.width, Screen.height);
            if (dpi < 50f || w <= 0 || !Application.isMobilePlatform) return DefaultSeparation;
            float widthMm = w / dpi * 25.4f;
            return Mathf.Clamp(63f / widthMm, 0.38f, 0.5f);
        }

        public void ResetLens()
        {
            SetLens(PhysicalSeparation(), DefaultRadius, DefaultK1, DefaultK2, DefaultVerticalOffset);
        }

        void Clamp()
        {
            lensSeparation = Mathf.Clamp(lensSeparation, 0.3f, 0.7f);
            lensRadius = Mathf.Clamp(lensRadius, 0.2f, 0.5f);
            k1 = Mathf.Clamp(k1, 0f, 1f);
            k2 = Mathf.Clamp(k2, 0f, 1f);
            verticalOffset = Mathf.Clamp(verticalOffset, -0.2f, 0.2f);
        }

        void Changed()
        {
            Clamp();
            Save();
            RebuildMeshes();
        }

        void Load()
        {
            lensSeparation = PlayerPrefs.GetFloat(Prefix + "separation", PhysicalSeparation());
            lensRadius = PlayerPrefs.GetFloat(Prefix + "radius", DefaultRadius);
            k1 = PlayerPrefs.GetFloat(Prefix + "k1", DefaultK1);
            k2 = PlayerPrefs.GetFloat(Prefix + "k2", DefaultK2);
            verticalOffset = PlayerPrefs.GetFloat(Prefix + "verticalOffset", DefaultVerticalOffset);
            Clamp();
        }

        void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "separation", lensSeparation);
            PlayerPrefs.SetFloat(Prefix + "radius", lensRadius);
            PlayerPrefs.SetFloat(Prefix + "k1", k1);
            PlayerPrefs.SetFloat(Prefix + "k2", k2);
            PlayerPrefs.SetFloat(Prefix + "verticalOffset", verticalOffset);
            PlayerPrefs.Save();
        }
    }
}
