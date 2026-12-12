// Floor-plan map drawn from the same layout JSON as the house. North-up, with a
// "you are here" arrow that shows position and heading and a horizontal YOU label behind it.
// It shows rooms, doors, exits and the assembly point but never the fire or smoke, so it gives
// layout knowledge only. Muted neutral surroundings; exits are drawn in high-contrast green and
// interior doors in amber, each cut cleanly into the wall line.
// The map is closed with the belt button (it reads CLOSE MAP while the map is open). The panel's
// own close button is kept as a hidden object only so existing references stay valid.
using System.Collections.Generic;
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class MapPanel : MonoBehaviour
    {
        const float MinX = -4f, MinZ = -5.5f, Span = 17.5f, Size = 0.9f;
        const int Px = 512;

        HouseLayout layout;
        Transform you, youLabel;
        Renderer quad;
        Material houseMat, practiceMat;
        readonly List<GameObject> houseLabels = new List<GameObject>();
        readonly List<GameObject> practiceLabels = new List<GameObject>();
        /// <summary>
        /// Kept for compatibility (EvacuationGame wires onActivate, demos reference it) but hidden:
        /// only the belt button closes the map, so there is a single close control.
        /// </summary>
        public Button3D closeButton;
        TextMesh title;
        string titleShown = "";

        static readonly Color Lawn = new Color(0.36f, 0.39f, 0.36f);        // muted grey-green
        static readonly Color Street = new Color(0.22f, 0.22f, 0.24f);
        static readonly Color Floor = new Color(0.94f, 0.92f, 0.87f);
        static readonly Color WallInk = new Color(0.08f, 0.08f, 0.08f);
        static readonly Color InteriorDoor = new Color(0.95f, 0.55f, 0.08f);
        static readonly Color ExitDoor = new Color(0.05f, 0.85f, 0.3f);
        static readonly Color ExitLabel = new Color(0.55f, 1f, 0.65f);
        static readonly Color AssemblyFill = new Color(0.05f, 0.85f, 0.3f);
        const float WallThickness = 0.22f;

        /// <summary>Title line; the countdown is shown here while the map hides the HUD timer.</summary>
        public void SetTitle(string s)
        {
            if (s == null) s = "";
            if (title == null || string.Equals(titleShown, s)) return;
            titleShown = s;
            title.text = s;
        }

        int titleSecond = int.MinValue;

        /// <summary>
        /// Allocation-free title countdown: rebuilds "FLOOR PLAN     m:ss" only when the second changes.
        /// Pass a negative value to show the plain "FLOOR PLAN" title.
        /// </summary>
        public void SetTitleCountdown(double secondsLeft)
        {
            int sec = secondsLeft < 0 ? -1 : (int)secondsLeft;
            if (sec == titleSecond) return;
            titleSecond = sec;
            SetTitle(sec < 0 ? "FLOOR PLAN" : "FLOOR PLAN     " + Hud.FormatClock(sec));
        }

        public bool Visible { get { return gameObject.activeSelf; } }

        public void Build(HouseLayout l, MaterialLibrary lib)
        {
            layout = l;
            var backdrop = MaterialLibrary.CreateQuad();
            backdrop.name = "MapBackdrop";
            Destroy(backdrop.GetComponent<Collider>());
            backdrop.transform.SetParent(transform, false);
            backdrop.transform.localPosition = new Vector3(0, 0.03f, 0.01f);
            backdrop.transform.localScale = new Vector3(Size + 0.08f, Size + 0.14f, 1);
            backdrop.GetComponent<Renderer>().sharedMaterial = lib.overlay;
            backdrop.GetComponent<Renderer>().sortingOrder = 0;
            MaterialLibrary.SetColor(backdrop.GetComponent<Renderer>(), new Color(0.08f, 0.08f, 0.1f, 0.92f));

            var q = MaterialLibrary.CreateQuad();
            q.name = "MapImage";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            q.transform.localScale = new Vector3(Size, Size, 1);
            quad = q.GetComponent<Renderer>();
            quad.sortingOrder = 1;
            houseMat = MaterialLibrary.WithTexture(lib.unlitTexture, DrawHouse());
            practiceMat = MaterialLibrary.WithTexture(lib.unlitTexture, DrawPractice());

            title = UiText.Crisp(MaterialLibrary.MakeText(transform, "Title", "FLOOR PLAN", new Vector3(0, Size / 2 + 0.035f, -0.002f), 0.04f, Color.white));
            titleShown = "FLOOR PLAN";
            foreach (var r in layout.rooms) houseLabels.Add(RoomLabel(r));
            foreach (var d in layout.doors)
            {
                if (d.tutorial || !IsExit(d)) continue;   // only exits are named; interior doors are just drawn
                float cx = d.axis == "x" ? d.hinge_x + d.width / 2 : d.hinge_x;
                float cz = d.axis == "z" ? d.hinge_z + d.width / 2 : d.hinge_z;
                // push the label outside the house, clear of the wall line
                float ox = 0f, oz = 0f;
                if (d.axis == "x") oz = InsideAnyRoom(cx, cz + 0.4f) ? -0.6f : 0.6f;
                else ox = InsideAnyRoom(cx + 0.4f, cz) ? -1.6f : 1.6f;
                houseLabels.Add(Label(d.label.ToUpperInvariant(), cx + ox, cz + oz, 0.026f, ExitLabel));
            }
            var a = layout.Node(layout.assembly_node);
            houseLabels.Add(Label("ASSEMBLY POINT", a.x + 1.2f, a.z - 0.9f, 0.026f, ExitLabel));
            houseLabels.Add(Label("STREET", 4f, -4.9f, 0.024f, new Color(0.85f, 0.85f, 0.85f)));
            houseLabels.Add(Label("N ^", 11.8f, 11.2f, 0.03f, Color.white));
            practiceLabels.Add(UiText.Crisp(MaterialLibrary.MakeText(transform, "PracticeTitle", "PRACTICE MAP\n(not this house)", new Vector3(0, 0.3f, -0.002f), 0.035f, new Color(1f, 0.95f, 0.6f))).gameObject);

            // you-are-here: a notched dart with a white outline, rotated to the heading
            var arrow = new GameObject("YouAreHere");
            arrow.AddComponent<MeshFilter>().sharedMesh = DartMesh();
            var ar = arrow.AddComponent<MeshRenderer>();
            you = arrow.transform;
            you.SetParent(transform, false);
            you.localScale = new Vector3(0.042f, 0.042f, 1);
            ar.sharedMaterial = lib.overlay;
            ar.sortingOrder = 4;
            MaterialLibrary.SetColor(ar, new Color(0.95f, 0.1f, 0.1f));

            var outline = new GameObject("Outline");
            outline.AddComponent<MeshFilter>().sharedMesh = arrow.GetComponent<MeshFilter>().sharedMesh;
            var outlineR = outline.AddComponent<MeshRenderer>();
            outline.transform.SetParent(you, false);
            outline.transform.localPosition = new Vector3(0, -0.04f, 0.001f);
            outline.transform.localScale = new Vector3(1.45f, 1.35f, 1);
            outlineR.sharedMaterial = lib.overlay;
            outlineR.sortingOrder = 3;
            MaterialLibrary.SetColor(outlineR, Color.white);

            // horizontal label, NOT a child of the arrow so it never rotates; placed behind the arrow
            var yl = UiText.Crisp(MaterialLibrary.MakeText(transform, "YouLabel", "YOU", Vector3.zero, 0.026f, new Color(0.85f, 0.05f, 0.05f)));
            youLabel = yl.transform;

            closeButton = Button3D.Create(transform, "MapClose", "Close map", new Vector3(0, -Size / 2 - 0.08f, -0.003f), new Vector2(0.3f, 0.08f), new Color(0.2f, 0.4f, 0.6f, 0.9f), lib);
            closeButton.interactable = false;
            closeButton.SetVisible(false);
            gameObject.SetActive(false);
        }

        static Mesh dartMesh;

        static Mesh DartMesh()
        {
            if (dartMesh != null) return dartMesh;
            dartMesh = new Mesh { name = "MM806_MapDart" };
            dartMesh.vertices = new[] { new Vector3(0, 0.5f, 0), new Vector3(0.38f, -0.5f, 0), new Vector3(0, -0.22f, 0), new Vector3(-0.38f, -0.5f, 0) };
            dartMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            dartMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            dartMesh.RecalculateBounds();
            return dartMesh;
        }

        GameObject Label(string text, float x, float z, float h, Color c)
        {
            return UiText.Crisp(MaterialLibrary.MakeText(transform, "L_" + text, text, ToLocal(x, z) + new Vector3(0, 0, -0.002f), h, c)).gameObject;
        }

        /// <summary>
        /// Room name centred in the room, shrunk so it stays inside the walls. A narrow, tall room
        /// whose name would get too small is labelled vertically instead.
        /// </summary>
        GameObject RoomLabel(LayoutRoom r)
        {
            const float nominal = 0.026f, minScale = 0.7f;
            float w = (Mathf.Abs(r.x2 - r.x1) - WallThickness * 2f) / Span * Size * 0.9f;   // usable width, map-local
            float hgt = (Mathf.Abs(r.z2 - r.z1) - WallThickness * 2f) / Span * Size * 0.9f;
            float need = EstimateWidth(r.name, nominal);
            float scale = need > 0 ? Mathf.Min(1f, w / need) : 1f;
            bool vertical = false;
            if (scale < minScale && hgt > w)
            {
                float vScale = Mathf.Min(1f, hgt / need);
                if (vScale > scale) { vertical = true; scale = vScale; }
            }
            var go = Label(r.name, (r.x1 + r.x2) / 2, (r.z1 + r.z2) / 2, nominal * Mathf.Max(scale, 0.5f), new Color(0.12f, 0.12f, 0.12f));
            if (vertical) go.transform.localRotation = Quaternion.Euler(0, 0, 90f);
            return go;
        }

        /// <summary>Rough width of a single-line label (Arial-like proportions, slightly generous).</summary>
        static float EstimateWidth(string text, float lineHeight)
        {
            return (text != null ? text.Length : 0) * lineHeight * 0.58f;
        }

        bool InsideAnyRoom(float x, float z)
        {
            foreach (var r in layout.rooms)
                if (x > Mathf.Min(r.x1, r.x2) && x < Mathf.Max(r.x1, r.x2) && z > Mathf.Min(r.z1, r.z2) && z < Mathf.Max(r.z1, r.z2)) return true;
            return false;
        }

        /// <summary>A door is an exit when one side of it is not inside any room (it opens to the outside).</summary>
        bool IsExit(LayoutDoor d)
        {
            float cx = d.axis == "x" ? d.hinge_x + d.width / 2 : d.hinge_x;
            float cz = d.axis == "z" ? d.hinge_z + d.width / 2 : d.hinge_z;
            const float o = 0.4f;
            if (d.axis == "x") return !InsideAnyRoom(cx, cz + o) || !InsideAnyRoom(cx, cz - o);
            return !InsideAnyRoom(cx + o, cz) || !InsideAnyRoom(cx - o, cz);
        }

        static Vector3 ToLocal(float x, float z)
        {
            return new Vector3(((x - MinX) / Span - 0.5f) * Size, ((z - MinZ) / Span - 0.5f) * Size, 0);
        }

        /// <summary>Opens the map world-locked in front of the participant (yaw only).</summary>
        public void ShowAt(Transform head, bool practice)
        {
            quad.sharedMaterial = practice ? practiceMat : houseMat;
            foreach (var g in houseLabels) g.SetActive(!practice);
            foreach (var g in practiceLabels) g.SetActive(practice);
            you.gameObject.SetActive(!practice);
            youLabel.gameObject.SetActive(!practice);
            var rot = Quaternion.Euler(0, head.eulerAngles.y, 0);
            slideTarget = head.position + rot * new Vector3(0, 0.0f, 1.05f);
            transform.rotation = rot * Quaternion.Euler(12f, 0, 0);
            if (!gameObject.activeSelf)
            {
                // fresh open: slide up from belt height and pop in
                slideT = 0f;
                transform.position = slideTarget + Vector3.down * SlideDrop;
                gameObject.SetActive(true);
                UiAnim.Pop(transform);
            }
            else if (slideT < 0f) transform.position = slideTarget;   // re-anchored while open: no slide
        }

        public void Hide() { slideT = -1f; gameObject.SetActive(false); }

        const float SlideSeconds = 0.25f, SlideDrop = 0.3f;
        Vector3 slideTarget;
        float slideT = -1f;      // < 0: not sliding

        void Update()
        {
            if (slideT < 0f) return;
            slideT += Time.unscaledDeltaTime;
            float k = slideT / SlideSeconds;
            if (k >= 1f) { transform.position = slideTarget; slideT = -1f; return; }
            transform.position = slideTarget + Vector3.down * (SlideDrop * (1f - Ease.OutCubic(k)));
        }

        public void UpdateYouAreHere(Vector3 worldPos, float worldYaw)
        {
            if (you == null) return;
            var p = ToLocal(worldPos.x, worldPos.z);
            you.localPosition = p + new Vector3(0, 0, -0.003f);
            you.localRotation = Quaternion.Euler(0, 0, -worldYaw);
            // label sits behind the arrow (opposite the heading) so it never covers the way ahead
            float rad = worldYaw * Mathf.Deg2Rad;
            var behind = new Vector3(-Mathf.Sin(rad), -Mathf.Cos(rad), 0) * 0.045f;
            if (youLabel != null) youLabel.localPosition = p + behind + new Vector3(0, 0, -0.004f);
        }

        // ------------------------------------------------------------------ rasterising
        Texture2D NewTex(Color bg, out Color[] px)
        {
            var t = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            px = new Color[Px * Px];
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            return t;
        }

        static void FillRect(Color[] px, float x1, float z1, float x2, float z2, Color c)
        {
            int ax = W(Mathf.Min(x1, x2), MinX), bx = W(Mathf.Max(x1, x2), MinX);
            int az = W(Mathf.Min(z1, z2), MinZ), bz = W(Mathf.Max(z1, z2), MinZ);
            for (int y = Mathf.Max(0, az); y < Mathf.Min(Px, bz); y++)
                for (int x = Mathf.Max(0, ax); x < Mathf.Min(Px, bx); x++)
                    px[y * Px + x] = c;
        }

        static void Line(Color[] px, float x1, float z1, float x2, float z2, float thicknessM, Color c)
        {
            float len = Mathf.Max(Mathf.Abs(x2 - x1), Mathf.Abs(z2 - z1));
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / Span * Px * 2));
            float h = thicknessM / 2;
            for (int i = 0; i <= steps; i++)
            {
                float f = (float)i / steps;
                float x = Mathf.Lerp(x1, x2, f), z = Mathf.Lerp(z1, z2, f);
                FillRect(px, x - h, z - h, x + h, z + h, c);
            }
        }

        static int W(float v, float min) { return Mathf.RoundToInt((v - min) / Span * Px); }

        Texture2D DrawHouse()
        {
            Color[] px;
            var t = NewTex(Lawn, out px);
            FillRect(px, MinX, MinZ, MinX + Span, -4.3f, Street);
            foreach (var r in layout.rooms) FillRect(px, r.x1, r.z1, r.x2, r.z2, Floor);
            foreach (var w in layout.walls) Line(px, w.x1, w.z1, w.x2, w.z2, WallThickness, WallInk);
            foreach (var d in layout.doors)
            {
                if (d.tutorial) continue;
                float ex = d.axis == "x" ? d.hinge_x + d.width : d.hinge_x;
                float ez = d.axis == "z" ? d.hinge_z + d.width : d.hinge_z;
                bool exit = IsExit(d);
                // cut the opening out of the wall, then draw a thick, high-contrast door bar in it
                Line(px, d.hinge_x, d.hinge_z, ex, ez, WallThickness + 0.04f, exit ? Lawn : Floor);
                Line(px, d.hinge_x, d.hinge_z, ex, ez, exit ? 0.26f : 0.18f, exit ? ExitDoor : InteriorDoor);
            }
            var a = layout.Node(layout.assembly_node);
            FillRect(px, a.x - 0.55f, a.z - 0.55f, a.x + 0.55f, a.z + 0.55f, Color.white);
            FillRect(px, a.x - 0.42f, a.z - 0.42f, a.x + 0.42f, a.z + 0.42f, AssemblyFill);
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        Texture2D DrawPractice()
        {
            Color[] px;
            var t = NewTex(new Color(0.75f, 0.75f, 0.78f), out px);
            FillRect(px, 1, 1, 9, 7, new Color(0.93f, 0.91f, 0.86f));
            Line(px, 1, 1, 9, 1, 0.22f, Color.black);
            Line(px, 1, 7, 9, 7, 0.22f, Color.black);
            Line(px, 1, 1, 1, 7, 0.22f, Color.black);
            Line(px, 9, 1, 9, 7, 0.22f, Color.black);
            Line(px, 5, 1, 5, 3.5f, 0.22f, Color.black);
            Line(px, 5, 4.5f, 5, 7, 0.22f, Color.black);
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
