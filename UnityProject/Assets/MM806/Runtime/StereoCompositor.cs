// Cardboard-style "two circular lenses" view for the built-in stereo mode.
// Each eye camera renders into its own RenderTexture; an orthographic camera far below the house
// (layer 31 only) draws two pre-distorted polar meshes that sample those textures. The mesh UVs
// carry a radial barrel pre-distortion (k1, k2) that counteracts the viewer's pincushion lenses,
// and the outer ring has alpha 0 so each circle fades to black. Outside the circles is pure black.
// Lens parameters are saved in PlayerPrefs ("MM806.lens.*"). Meshes and textures are rebuilt only
// when a parameter or the screen size changes, so there are no per-frame allocations.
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

        public Camera CompositorCamera { get { return cam; } }
        public bool Active { get { return active; } }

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

            leftMesh = MakeLens("LeftLens", leftMat, out leftRenderer);
            rightMesh = MakeLens("RightLens", rightMat, out rightRenderer);

            Load();
            RebuildMeshes();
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
            if (on) RebuildAll();
            else ReleaseTargets();
        }

        void LateUpdate()
        {
            if (!active) return;
            if (Screen.width != screenW || Screen.height != screenH) RebuildAll();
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
            ReleaseTargets();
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
            float cx = lensSeparation * aspect;     // half the centre distance, in ortho units
            float radius = Mathf.Min(2f * lensRadius, cx, (1f - lensSeparation) * aspect);
            float cy = 2f * verticalOffset;
            BuildLens(leftMesh, -cx, cy, radius, rtAspect);
            BuildLens(rightMesh, cx, cy, radius, rtAspect);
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
