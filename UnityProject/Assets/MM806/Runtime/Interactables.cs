// Scene-side views of doors, teleport markers and 3D buttons. They hold no rules:
// the EvacuationGame asks the engine-free session what is allowed and updates these views.
using MM806.Core;
using UnityEngine;

namespace MM806.Runtime
{
    public class DoorView : GazeTarget
    {
        public string doorId;
        public float swing = 1f;
        public bool Open { get; private set; }
        Transform pivot;
        Renderer panel;
        Color baseColor;
        float angle, targetAngle;
        bool highlighted;

        public void Init(LayoutDoor d, Transform pivotTransform, Renderer panelRenderer, Color color)
        {
            doorId = d.id;
            swing = d.swing;
            pivot = pivotTransform;
            panel = panelRenderer;
            baseColor = color;
            onHighlight = h => { highlighted = h; Refresh(); };
            SetOpen(d.open_initially, true);
        }

        public void SetOpen(bool open, bool instant = false)
        {
            Open = open;
            targetAngle = open ? 90f * swing : 0f;
            if (instant) { angle = targetAngle; pivot.localRotation = Quaternion.Euler(0, angle, 0); }
            hint = open ? "Close door" : "Open door";
        }

        public void SetUsable(bool usable)
        {
            interactable = usable;
            Refresh();
        }

        void Refresh()
        {
            var c = highlighted && interactable ? Color.Lerp(baseColor, new Color(0.4f, 0.9f, 1f), 0.45f) : baseColor;
            MaterialLibrary.SetColor(panel, c);
        }

        void Update()
        {
            if (Mathf.Approximately(angle, targetAngle)) return;
            angle = Mathf.MoveTowards(angle, targetAngle, 220f * Time.unscaledDeltaTime);
            pivot.localRotation = Quaternion.Euler(0, angle, 0);
        }
    }

    public class TeleportMarker : GazeTarget
    {
        public string nodeId;
        public string reason = TeleportReason.NotAdjacent;
        Renderer disc, beam;
        bool highlighted;

        static readonly Color Available = new Color(0.25f, 0.85f, 1f, 1f);
        static readonly Color Closed = new Color(0.55f, 0.55f, 0.6f, 1f);
        static readonly Color Danger = new Color(1f, 0.25f, 0.15f, 1f);

        public void Init(string id, Renderer discRenderer, Renderer beamRenderer)
        {
            nodeId = id;
            disc = discRenderer;
            beam = beamRenderer;
            onHighlight = h => { highlighted = h; Refresh(); };
        }

        /// <summary>Shows the marker only for neighbours the participant could try to reach.</summary>
        public void SetReason(string r)
        {
            reason = r;
            bool visible = r == TeleportReason.Moved || r == TeleportReason.DoorClosed || r == TeleportReason.Blocked;
            gameObject.SetActive(visible);
            interactable = visible;
            switch (r)
            {
                case TeleportReason.DoorClosed: hint = "Door is closed"; break;
                case TeleportReason.Blocked: hint = "Go this way?"; break;
                default: hint = "Move here"; break;
            }
            Refresh();
        }

        void Refresh()
        {
            if (disc == null) return;
            Color c = reason == TeleportReason.Blocked ? Danger : reason == TeleportReason.DoorClosed ? Closed : Available;
            if (highlighted) c = Color.Lerp(c, Color.white, 0.5f);
            MaterialLibrary.SetColor(disc, c);
            MaterialLibrary.SetColor(beam, new Color(c.r, c.g, c.b, highlighted ? 0.45f : 0.22f));
        }

        void Update()
        {
            if (beam != null)
            {
                float s = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 3f);
                disc.transform.localScale = new Vector3(0.6f * s, 0.01f, 0.6f * s);
            }
        }
    }

    public class Button3D : GazeTarget
    {
        Renderer back;
        TextMesh label;
        Color color;
        bool highlighted;

        public static Button3D Create(Transform parent, string name, string text, Vector3 localPos, Vector2 size, Color color, MaterialLibrary lib)
        {
            var go = MaterialLibrary.CreateQuad();
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            Object.Destroy(go.GetComponent<MeshCollider>());
            var col = go.AddComponent<BoxCollider>();
            col.size = new Vector3(1, 1, 0.05f);
            var b = go.AddComponent<Button3D>();
            b.back = go.GetComponent<Renderer>();
            b.back.sharedMaterial = lib.overlay;
            b.back.sortingOrder = 5;
            b.color = color;
            // label is a sibling-level child with unit scale so text size is independent of the button size
            var holder = new GameObject(name + "_Label").transform;
            holder.SetParent(parent, false);
            holder.localPosition = localPos + new Vector3(0, 0, -0.005f);
            b.label = UiText.Crisp(MaterialLibrary.MakeText(holder, "Text", text, Vector3.zero, Mathf.Min(0.06f, size.y * 0.42f), Color.white));
            b.onHighlight = h => { b.highlighted = h; b.Refresh(); };
            b.Refresh();
            return b;
        }

        public void SetText(string t) { if (label != null) label.text = t; }

        public void SetVisible(bool v)
        {
            gameObject.SetActive(v);
            if (label != null) label.transform.parent.gameObject.SetActive(v);
        }

        void Refresh()
        {
            var c = highlighted ? Color.Lerp(color, Color.white, 0.35f) : color;
            MaterialLibrary.SetColor(back, c);
        }
    }

    /// <summary>
    /// Buttons that sit low in front of the participant and follow body yaw lazily, so they can be
    /// reached by looking down (head-locked buttons cannot be gazed at).
    /// Default placement: about 0.85 m from the eyes, 40 degrees below the horizon, tilted to face the
    /// eyes. The 0.1 m buttons then cover roughly 37-43 degrees down, so looking straight ahead in the
    /// 70-degree desktop view (bottom edge 35 degrees down) they are fully out of view rather than cut
    /// in half, and looking down 30 degrees shows them whole.
    /// </summary>
    public class BeltFollower : MonoBehaviour
    {
        public Transform head;
        public float distance = 0.65f;
        public float drop = 0.55f;
        public float followAngle = 35f;
        float yaw;

        public void SnapNow()
        {
            if (head == null) return;
            yaw = head.eulerAngles.y;
            Place();
        }

        void LateUpdate()
        {
            if (head == null) return;
            float headYaw = head.eulerAngles.y;
            // follow only when the participant has turned away; looking down does not move the belt
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, headYaw)) > followAngle)
                yaw = Mathf.MoveTowardsAngle(yaw, headYaw, 120f * Time.unscaledDeltaTime);
            Place();
        }

        void Place()
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            transform.position = head.position + rot * new Vector3(0, -drop, distance);
            // tilt the belt so its face is perpendicular to the line of sight from the eyes
            float tilt = Mathf.Atan2(drop, Mathf.Max(0.01f, distance)) * Mathf.Rad2Deg;
            transform.rotation = rot * Quaternion.Euler(tilt, 0, 0);
        }
    }

    /// <summary>
    /// Sharper TextMesh labels without TextMesh Pro: render the glyphs from a large font size and
    /// shrink characterSize by the same factor, so the world size is unchanged but the glyph atlas
    /// has more pixels per letter. Idempotent (a label already at CrispFontSize is left alone).
    /// </summary>
    public static class UiText
    {
        public const int CrispFontSize = 128;

        public static TextMesh Crisp(TextMesh tm)
        {
            if (tm == null) return null;
            int from = tm.fontSize > 0 ? tm.fontSize : 64;
            if (from != CrispFontSize)
            {
                tm.characterSize *= (float)from / CrispFontSize;
                tm.fontSize = CrispFontSize;
            }
            return tm;
        }
    }
}
