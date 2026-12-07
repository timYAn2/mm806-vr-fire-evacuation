// Floor-plan map drawn from the same layout JSON as the house. North-up, with a
// "you are here" arrow that shows position and heading. It shows rooms, doors, exits
// and the assembly point but never the fire, so it gives layout knowledge only.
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
        Transform you;
        Renderer quad;
        Material houseMat, practiceMat;
        readonly List<GameObject> houseLabels = new List<GameObject>();
        readonly List<GameObject> practiceLabels = new List<GameObject>();
        public Button3D closeButton;
        TextMesh title;

        /// <summary>Title line; the countdown is shown here while the map hides the HUD timer.</summary>
        public void SetTitle(string s) { if (title != null && title.text != s) title.text = s; }

        public bool Visible { get { return gameObject.activeSelf; } }

        public void Build(HouseLayout l, MaterialLibrary lib)
        {
            layout = l;
            var backdrop = MaterialLibrary.CreateQuad();
            backdrop.name = "MapBackdrop";
            Destroy(backdrop.GetComponent<Collider>());
            backdrop.transform.SetParent(transform, false);
            backdrop.transform.localPosition = new Vector3(0, -0.03f, 0.01f);
            backdrop.transform.localScale = new Vector3(Size + 0.08f, Size + 0.22f, 1);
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

            title = MaterialLibrary.MakeText(transform, "Title", "FLOOR PLAN", new Vector3(0, Size / 2 + 0.035f, -0.002f), 0.04f, Color.white);
            foreach (var r in layout.rooms)
                houseLabels.Add(Label(r.name, (r.x1 + r.x2) / 2, (r.z1 + r.z2) / 2, 0.026f, new Color(0.1f, 0.1f, 0.1f)));
            foreach (var d in layout.doors)
            {
                if (d.tutorial) continue;
                float cx = d.axis == "x" ? d.hinge_x + d.width / 2 : d.hinge_x;
                float cz = d.axis == "z" ? d.hinge_z + d.width / 2 : d.hinge_z;
                float oz = d.axis == "x" ? (cz > 4 ? 0.55f : -0.55f) : 0f;
                if (d.id != "D_BED") houseLabels.Add(Label(d.label.ToUpperInvariant(), cx, cz + oz, 0.024f, new Color(1f, 0.95f, 0.6f)));
            }
            var a = layout.Node(layout.assembly_node);
            houseLabels.Add(Label("ASSEMBLY POINT", a.x + 1.2f, a.z - 0.9f, 0.026f, new Color(0.5f, 1f, 0.5f)));
            houseLabels.Add(Label("STREET", 4f, -4.9f, 0.024f, new Color(0.85f, 0.85f, 0.85f)));
            houseLabels.Add(Label("N ^", 11.8f, 11.2f, 0.03f, Color.white));
            practiceLabels.Add(MaterialLibrary.MakeText(transform, "PracticeTitle", "PRACTICE MAP\n(not this house)", new Vector3(0, 0.3f, -0.002f), 0.035f, new Color(1f, 0.95f, 0.6f)).gameObject);

            var arrow = new GameObject("YouAreHere");
            var mesh = new Mesh { name = "Arrow" };
            mesh.vertices = new[] { new Vector3(0, 0.5f, 0), new Vector3(0.35f, -0.5f, 0), new Vector3(-0.35f, -0.5f, 0) };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.colors = new[] { Color.white, Color.white, Color.white };
            mesh.RecalculateBounds();
            arrow.AddComponent<MeshFilter>().sharedMesh = mesh;
            arrow.AddComponent<MeshRenderer>();
            you = arrow.transform;
            you.SetParent(transform, false);
            you.localScale = new Vector3(0.028f, 0.045f, 1);
            arrow.GetComponent<Renderer>().sharedMaterial = lib.overlay;
            arrow.GetComponent<Renderer>().sortingOrder = 3;
            MaterialLibrary.SetColor(arrow.GetComponent<Renderer>(), new Color(1f, 0.15f, 0.15f));
            houseLabels.Add(MaterialLibrary.MakeText(you, "YouLabel", "YOU", new Vector3(0, 0.9f, -0.01f), 0.6f, new Color(1f, 0.4f, 0.4f)).gameObject);

            closeButton = Button3D.Create(transform, "MapClose", "Close map", new Vector3(0, -Size / 2 - 0.08f, -0.003f), new Vector2(0.3f, 0.08f), new Color(0.2f, 0.4f, 0.6f, 0.9f), lib);
            gameObject.SetActive(false);
        }

        GameObject Label(string text, float x, float z, float h, Color c)
        {
            return MaterialLibrary.MakeText(transform, "L_" + text, text, ToLocal(x, z) + new Vector3(0, 0, -0.002f), h, c).gameObject;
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
            var rot = Quaternion.Euler(0, head.eulerAngles.y, 0);
            transform.position = head.position + rot * new Vector3(0, 0.0f, 1.05f);
            transform.rotation = rot * Quaternion.Euler(12f, 0, 0);
            gameObject.SetActive(true);
        }

        public void Hide() { gameObject.SetActive(false); }

        public void UpdateYouAreHere(Vector3 worldPos, float worldYaw)
        {
            if (you == null) return;
            you.localPosition = ToLocal(worldPos.x, worldPos.z) + new Vector3(0, 0, -0.003f);
            you.localRotation = Quaternion.Euler(0, 0, -worldYaw);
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
            var t = NewTex(new Color(0.55f, 0.72f, 0.48f), out px);              // lawn
            FillRect(px, MinX, MinZ, MinX + Span, -4.3f, new Color(0.35f, 0.35f, 0.37f)); // street
            foreach (var r in layout.rooms) FillRect(px, r.x1, r.z1, r.x2, r.z2, new Color(0.93f, 0.91f, 0.86f));
            foreach (var w in layout.walls) Line(px, w.x1, w.z1, w.x2, w.z2, 0.22f, new Color(0.1f, 0.1f, 0.1f));
            foreach (var d in layout.doors)
            {
                if (d.tutorial) continue;
                float ex = d.axis == "x" ? d.hinge_x + d.width : d.hinge_x;
                float ez = d.axis == "z" ? d.hinge_z + d.width : d.hinge_z;
                Line(px, d.hinge_x, d.hinge_z, ex, ez, 0.12f, new Color(0.65f, 0.38f, 0.15f));
            }
            var a = layout.Node(layout.assembly_node);
            FillRect(px, a.x - 0.45f, a.z - 0.45f, a.x + 0.45f, a.z + 0.45f, new Color(0.1f, 0.65f, 0.15f));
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
