// Shared materials. The editor scene setup (MM806 > 1. Create Evacuation Scene) saves these
// as .mat assets and assigns them here, so a player build includes every shader it needs.
// In an empty scene in the editor, missing slots fall back to Shader.Find.
using UnityEngine;
using UnityEngine.Rendering;

namespace MM806.Runtime
{
    public class MaterialLibrary : MonoBehaviour
    {
        public Material lit;              // walls, floors, furniture (Standard or URP/Lit)
        public Material unlit;            // markers, beams, signs (Unlit/Color)
        public Material transparent;      // fades, highlights, map backdrop (Sprites/Default)
        public Material unlitTexture;     // floor-plan map (Unlit/Texture)
        public Material particleAlpha;    // smoke
        public Material particleAdditive; // flames, sparks
        public Material overlay;          // UI panels, buttons, reticle, fade (MM806/OverlayColor, drawn on top)
        public Material overlayText;      // TextMesh labels (MM806/OverlayText, drawn after overlay)
        public Material lensComposite;    // keeps MM806/LensComposite in player builds (two-lens stereo view)
        public Material skybox;           // Skybox/Cubemap (night HDRI assigned at runtime)

        public static MaterialLibrary Instance { get; private set; }
        static Material sharedText;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static MaterialPropertyBlock block;
        static Texture2D softTexture;
        static Font font;

        public static bool UsingSrp { get { return GraphicsSettings.currentRenderPipeline != null; } }

        public static string[] LitShaders { get { return UsingSrp ? new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit" } : new[] { "Standard", "Legacy Shaders/Diffuse" }; } }
        public static readonly string[] UnlitShaders = { "Unlit/Color" };
        public static readonly string[] TransparentShaders = { "Sprites/Default" };
        public static readonly string[] TextureShaders = { "MM806/OverlayTexture", "Unlit/Texture" };
        public static readonly string[] OverlayShaders = { "MM806/OverlayColor", "Sprites/Default" };
        public static readonly string[] OverlayTextShaders = { "MM806/OverlayText", "GUI/Text Shader" };
        public static readonly string[] ParticleAlphaShaders = { "Legacy Shaders/Particles/Alpha Blended", "Particles/Standard Unlit", "Universal Render Pipeline/Particles/Unlit", "Sprites/Default" };
        public static readonly string[] ParticleAddShaders = { "Legacy Shaders/Particles/Additive", "Particles/Standard Unlit", "Universal Render Pipeline/Particles/Unlit", "Sprites/Default" };

        public static Shader FindFirst(string[] names)
        {
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        public void EnsureFallbacks()
        {
            if (lit == null) lit = new Material(FindFirst(LitShaders)) { name = "MM806_Lit_runtime" };
            if (unlit == null) unlit = new Material(FindFirst(UnlitShaders)) { name = "MM806_Unlit_runtime" };
            if (transparent == null) transparent = new Material(FindFirst(TransparentShaders)) { name = "MM806_Transparent_runtime" };
            if (unlitTexture == null) unlitTexture = new Material(FindFirst(TextureShaders)) { name = "MM806_Texture_runtime" };
            if (particleAlpha == null) particleAlpha = new Material(FindFirst(ParticleAlphaShaders)) { name = "MM806_Smoke_runtime" };
            if (particleAdditive == null) particleAdditive = new Material(FindFirst(ParticleAddShaders)) { name = "MM806_Fire_runtime" };
            if (overlay == null) overlay = new Material(FindFirst(OverlayShaders)) { name = "MM806_Overlay_runtime" };
            if (overlayText == null) overlayText = new Material(FindFirst(OverlayTextShaders)) { name = "MM806_OverlayText_runtime" };
            if (skybox == null) { var sh = Shader.Find("Skybox/Cubemap"); if (sh != null) skybox = new Material(sh) { name = "MM806_Skybox_runtime" }; }
            Instance = this;
            sharedText = null;
        }

        static readonly System.Collections.Generic.Dictionary<Color32, Material> litByColor = new System.Collections.Generic.Dictionary<Color32, Material>();

        /// <summary>
        /// Shared lit material per colour (cached). Unlike SetColor (a property block), renderers that share one of
        /// these can be static-batched together, which keeps draw calls low on the phone.
        /// </summary>
        public Material LitColor(Color c)
        {
            var key = (Color32)c;
            Material m;
            if (litByColor.TryGetValue(key, out m) && m != null) return m;
            m = new Material(lit) { name = "MM806_Lit_" + key.r + "_" + key.g + "_" + key.b, enableInstancing = true };
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            litByColor[key] = m;
            return m;
        }

        /// <summary>Per-renderer colour without creating material instances.</summary>
        public static void SetColor(Renderer r, Color c)
        {
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(ColorId, c);
            block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(block);
        }

        static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
        static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");

        /// <summary>Use a textured material on a renderer with world-size tiling (white tint).</summary>
        public static void SetTextured(Renderer r, Material m, Vector2 tiling)
        {
            r.sharedMaterial = m;
            if (block == null) block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetColor(ColorId, Color.white);
            block.SetColor(BaseColorId, Color.white);
            block.SetVector(MainTexStId, new Vector4(tiling.x, tiling.y, 0, 0));
            block.SetVector(BaseMapStId, new Vector4(tiling.x, tiling.y, 0, 0));
            r.SetPropertyBlock(block);
        }

        static Texture2D flameTex, smokeTex;

        static float Fbm(float x, float y)
        {
            float v = 0, a = 0.5f, f = 1;
            for (int i = 0; i < 4; i++) { v += a * Mathf.PerlinNoise(x * f + 13.1f * i, y * f + 7.7f * i); f *= 2; a *= 0.5f; }
            return v;
        }

        /// <summary>Procedural tongue-of-flame sprite (white; the particle colour tints it).</summary>
        public static Texture2D FlameTexture()
        {
            if (flameTex != null) return flameTex;
            const int n = 128;
            flameTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "MM806_Flame", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n;           // v: 0 bottom .. 1 top
                    float turb = (Fbm(u * 2.5f, v * 3f) - 0.5f) * 0.5f;
                    float width = 0.55f * Mathf.Pow(Mathf.Clamp01(1f - v), 0.7f) * Mathf.SmoothStep(0f, 1f, v * 4f + 0.2f);
                    float d = Mathf.Abs(u + turb * v) / Mathf.Max(width, 1e-3f);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a) * Mathf.Clamp01(1.2f - v);
                    float core = Mathf.Clamp01(1f - d * 1.6f);                        // brighter core
                    byte c = (byte)(200 + 55 * core);
                    px[y * n + x] = new Color32(c, c, c, (byte)(a * 255));
                }
            flameTex.SetPixels32(px);
            flameTex.Apply();
            return flameTex;
        }

        /// <summary>Procedural billowy smoke puff (fractal noise inside a soft disc).</summary>
        public static Texture2D SmokeTexture()
        {
            if (smokeTex != null) return smokeTex;
            const int n = 128;
            smokeTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "MM806_Smoke", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float noise = Fbm(u * 2.2f + 3f, v * 2.2f + 5f);
                    float a = Mathf.Clamp01((1f - r) * 1.6f) * Mathf.Clamp01(noise * 1.8f - 0.25f);
                    byte g = (byte)(170 + 85 * noise);
                    px[y * n + x] = new Color32(g, g, g, (byte)(a * 255));
                }
            smokeTex.SetPixels32(px);
            smokeTex.Apply();
            return smokeTex;
        }

        /// <summary>Radial soft dot used by smoke and flame particles.</summary>
        public static Texture2D SoftDot()
        {
            if (softTexture != null) return softTexture;
            const int n = 64;
            softTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "MM806_SoftDot", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            softTexture.SetPixels32(px);
            softTexture.Apply();
            return softTexture;
        }

        public static Material WithTexture(Material template, Texture tex)
        {
            var m = new Material(template);
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            return m;
        }

        static Mesh coloredQuad;

        /// <summary>
        /// Like CreatePrimitive(Quad) but the mesh carries white vertex colours, so Sprites/Default
        /// tinting through _Color works on every graphics API.
        /// </summary>
        public static GameObject CreateQuad()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            if (coloredQuad == null)
            {
                var src = go.GetComponent<MeshFilter>().sharedMesh;
                coloredQuad = Object.Instantiate(src);
                coloredQuad.name = "MM806_ColoredQuad";
                var cols = new Color[coloredQuad.vertexCount];
                for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
                coloredQuad.colors = cols;
            }
            go.GetComponent<MeshFilter>().sharedMesh = coloredQuad;
            var mc = go.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = coloredQuad;
            return go;
        }

        public static Font BuiltinFont()
        {
            if (font != null) return font;
            // Unity 2022.2+ ships LegacyRuntime.ttf; older versions ship Arial.ttf.
            foreach (var n in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
            {
                try { font = Resources.GetBuiltinResource<Font>(n); } catch { font = null; }
                if (font != null) break;
            }
            return font;
        }

        public static TextMesh MakeText(Transform parent, string name, string text, Vector3 localPos, float height, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter, TextAlignment align = TextAlignment.Center)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            var f = BuiltinFont();
            if (f != null)
            {
                tm.font = f;
                if (sharedText == null && Instance != null && Instance.overlayText != null)
                {
                    sharedText = new Material(Instance.overlayText) { name = "MM806_Text" };
                    sharedText.mainTexture = f.material.mainTexture;
                }
                go.GetComponent<MeshRenderer>().sharedMaterial = sharedText != null ? sharedText : f.material;
            }
            // draw text after the translucent panels it sits on (equal-distance transparent sorting is otherwise arbitrary)
            go.GetComponent<MeshRenderer>().sortingOrder = 100;
            tm.fontSize = 128;               // large glyphs, small character size: crisp text in the headset
            tm.characterSize = height / 12.8f; // ~line height in metres
            tm.anchor = anchor;
            tm.alignment = align;
            tm.color = color;
            tm.text = text;
            return tm;
        }
    }
}
