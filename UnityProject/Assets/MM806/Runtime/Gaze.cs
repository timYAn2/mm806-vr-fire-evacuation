// Gaze selection for low-cost headsets: a ray from the centre of the view, a reticle with a
// dwell progress ring, and confirmation by dwell OR by the headset button / click / tap.
// A dwell activation needs the gaze to leave the target before it can fire again, so one
// stay never produces repeated triggers.
using System;
using UnityEngine;

namespace MM806.Runtime
{
    public class GazeTarget : MonoBehaviour
    {
        public float dwellSeconds = -1f;       // < 0: use the interactor default
        public bool interactable = true;
        public string hint = "";               // shown under the reticle while gazed
        public Action onActivate;
        public Action<bool> onHighlight;

        public virtual string CurrentHint() { return hint; }
    }

    public class GazeInteractor : MonoBehaviour
    {
        public Transform head;
        public float defaultDwell = 1.5f;
        public float maxDistance = 30f;
        public Hud hud;

        GazeTarget current;
        float dwell;
        bool firedThisStay;
        Transform reticle, ring;
        Renderer ringRenderer;

        public GazeTarget Current { get { return current; } }

        public void Build(MaterialLibrary lib)
        {
            reticle = MaterialLibrary.CreateQuad().transform;
            reticle.name = "Reticle";
            Destroy(reticle.GetComponent<Collider>());
            reticle.SetParent(head, false);
            reticle.localPosition = new Vector3(0, 0, 2f);
            reticle.localScale = Vector3.one * 0.02f;
            var rr = reticle.GetComponent<Renderer>();
            rr.sharedMaterial = lib.overlay;
            MaterialLibrary.SetColor(rr, Color.white);
            rr.sortingOrder = 200;

            ring = MaterialLibrary.CreateQuad().transform;
            ring.name = "DwellRing";
            Destroy(ring.GetComponent<Collider>());
            ring.SetParent(head, false);
            ring.localPosition = new Vector3(0, 0, 2.001f);
            ringRenderer = ring.GetComponent<Renderer>();
            ringRenderer.sharedMaterial = lib.overlay;
            MaterialLibrary.SetColor(ringRenderer, new Color(0.2f, 0.8f, 1f, 0.6f));
            ringRenderer.sortingOrder = 199;
            ring.localScale = Vector3.zero;
        }

        public void Clear()
        {
            SetCurrent(null);
        }

        void SetCurrent(GazeTarget t)
        {
            if (current == t) return;
            if (current != null && current.onHighlight != null) current.onHighlight(false);
            current = t;
            dwell = 0f;
            firedThisStay = false;
            if (current != null && current.onHighlight != null) current.onHighlight(true);
        }

        void Update()
        {
            if (head == null) return;
            GazeTarget hit = null;
            RaycastHit info;
            if (Physics.Raycast(head.position, head.forward, out info, maxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                hit = info.collider.GetComponentInParent<GazeTarget>();
                if (hit != null && (!hit.interactable || !hit.isActiveAndEnabled)) hit = null;
            }
            SetCurrent(hit);

            // keep the reticle at the gazed surface so it never hides behind a near wall or doubles in stereo
            float d = Mathf.Clamp((info.collider != null ? info.distance : 3f) * 0.95f, 0.4f, 4f);
            if (reticle != null)
            {
                reticle.localPosition = new Vector3(0, 0, d);
                reticle.localScale = Vector3.one * 0.01f * d;
            }
            if (ring != null) ring.localPosition = new Vector3(0, 0, d + 0.001f);

            float need = current != null && current.dwellSeconds > 0 ? current.dwellSeconds : defaultDwell;
            if (current != null && !firedThisStay) dwell += Time.unscaledDeltaTime;
            float p = current != null && !firedThisStay ? Mathf.Clamp01(dwell / need) : 0f;
            float dist = ring != null ? ring.localPosition.z : 2f;
            if (ring != null) ring.localScale = Vector3.one * (0.01f + 0.03f * p) * dist * (p > 0 ? 1 : 0);
            if (hud != null) hud.SetGazeHint(current != null ? current.CurrentHint() : "");

            if (current == null) return;
            bool clicked = InputAdapter.Down(Cmd.Confirm);
            if (clicked || (!firedThisStay && dwell >= need))
            {
                firedThisStay = true;
                var target = current;
                if (target.onActivate != null) target.onActivate();
            }
        }
    }
}
