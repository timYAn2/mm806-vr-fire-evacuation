// One place for all device input so the rest of the code works with either the legacy
// Input Manager or the Input System package (whichever the project has enabled).
using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MM806.Runtime
{
    public enum Cmd
    {
        Confirm,        // left click / space / screen tap (Cardboard button)
        Map,            // M
        Quit,           // Esc / Android back
        Reset,          // R
        VolumeUp,       // = or +
        VolumeDown,     // -
        ChooseMap,      // 1 (facilitator, briefing only)
        ChooseNoMap,    // 2 (facilitator, briefing only)
        TimeUp,         // ]  (+15 s, briefing only)
        TimeDown,       // [  (-15 s, briefing only)
        Recenter,       // C
        ToggleStereo,   // V
        ToggleScore,    // S (show/hide route errors on the feedback screen)
        TurnLeft,       // Q or left arrow
        TurnRight,      // E or right arrow
        Facilitator,    // F (show/hide the facilitator panel; on a phone: triple-tap the top-left corner)
        Start,          // Enter (facilitator starts the round once the headset is on)
        StayLow,        // L (crouch below the smoke / stand up)
    }

    public static class InputAdapter
    {
        public static bool Down(Cmd c)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            switch (c)
            {
                case Cmd.Confirm:
                    if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space)) return true;
                    for (int i = 0; i < Input.touchCount; i++)
                        if (Input.GetTouch(i).phase == TouchPhase.Began && !InCorner(Input.GetTouch(i).position, 0.18f)
                            && !InTouchButtons(Input.GetTouch(i).position)) return true;
                    return false;
                case Cmd.Map: return Input.GetKeyDown(KeyCode.M);
                case Cmd.Quit: return Input.GetKeyDown(KeyCode.Escape);
                case Cmd.Reset: return Input.GetKeyDown(KeyCode.R);
                case Cmd.VolumeUp: return Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus);
                case Cmd.VolumeDown: return Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus);
                case Cmd.ChooseMap: return Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1);
                case Cmd.ChooseNoMap: return Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2);
                case Cmd.TimeUp: return Input.GetKeyDown(KeyCode.RightBracket);
                case Cmd.TimeDown: return Input.GetKeyDown(KeyCode.LeftBracket);
                case Cmd.Recenter: return Input.GetKeyDown(KeyCode.C);
                case Cmd.ToggleStereo: return Input.GetKeyDown(KeyCode.V);
                case Cmd.ToggleScore: return Input.GetKeyDown(KeyCode.S);
                case Cmd.TurnLeft: return Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.LeftArrow);
                case Cmd.TurnRight: return Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.RightArrow);
                case Cmd.Facilitator: return Input.GetKeyDown(KeyCode.F);
                case Cmd.Start: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
                case Cmd.StayLow: return Input.GetKeyDown(KeyCode.L);
            }
            return false;
#elif ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            switch (c)
            {
                case Cmd.Confirm:
                    if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
                    if (k != null && k.spaceKey.wasPressedThisFrame) return true;
                    return Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame
                           && !InCorner(Touchscreen.current.primaryTouch.position.ReadValue(), 0.18f)
                           && !InTouchButtons(Touchscreen.current.primaryTouch.position.ReadValue());
                case Cmd.Map: return k != null && k.mKey.wasPressedThisFrame;
                case Cmd.Quit: return k != null && k.escapeKey.wasPressedThisFrame;
                case Cmd.Reset: return k != null && k.rKey.wasPressedThisFrame;
                case Cmd.VolumeUp: return k != null && (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame);
                case Cmd.VolumeDown: return k != null && (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame);
                case Cmd.ChooseMap: return k != null && (k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame);
                case Cmd.ChooseNoMap: return k != null && (k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame);
                case Cmd.TimeUp: return k != null && k.rightBracketKey.wasPressedThisFrame;
                case Cmd.TimeDown: return k != null && k.leftBracketKey.wasPressedThisFrame;
                case Cmd.Recenter: return k != null && k.cKey.wasPressedThisFrame;
                case Cmd.ToggleStereo: return k != null && k.vKey.wasPressedThisFrame;
                case Cmd.ToggleScore: return k != null && k.sKey.wasPressedThisFrame;
                case Cmd.TurnLeft: return k != null && (k.qKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame);
                case Cmd.TurnRight: return k != null && (k.eKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame);
                case Cmd.Facilitator: return k != null && k.fKey.wasPressedThisFrame;
                case Cmd.Start: return k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
                case Cmd.StayLow: return k != null && k.lKey.wasPressedThisFrame;
            }
            return false;
#else
            return false;
#endif
        }

        /// <summary>A touch that began this frame inside the top-left corner of the screen (fractions of width/height).</summary>
        public static bool CornerTapBegan(float fraction = 0.18f)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began && InCorner(t.position, fraction)) return true;
            }
            return false;
#elif ENABLE_INPUT_SYSTEM
            var ts = Touchscreen.current;
            return ts != null && ts.primaryTouch.press.wasPressedThisFrame && InCorner(ts.primaryTouch.position.ReadValue(), fraction);
#else
            return false;
#endif
        }

        /// <summary>The phone's on-screen buttons (screen pixels, origin bottom left), kept current by
        /// PlayerRig. A touch inside one never counts as a Confirm tap.</summary>
        public static Rect[] TouchButtons = new Rect[0];

        static bool InTouchButtons(Vector2 p)
        {
            foreach (var r in TouchButtons) if (r.Contains(p)) return true;
            return false;
        }

        /// <summary>A touch that began this frame inside the given rect (screen pixels, origin bottom left).</summary>
        public static bool TapBeganIn(Rect rect)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began && rect.Contains(t.position)) return true;
            }
            return false;
#elif ENABLE_INPUT_SYSTEM
            var ts = Touchscreen.current;
            return ts != null && ts.primaryTouch.press.wasPressedThisFrame && rect.Contains(ts.primaryTouch.position.ReadValue());
#else
            return false;
#endif
        }

        static bool InCorner(Vector2 p, float fraction)
        {
            return p.x < Screen.width * fraction && p.y > Screen.height * (1f - fraction);
        }

        /// <summary>Mouse movement while the right button is held (desktop look).</summary>
        public static Vector2 LookDelta()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!Input.GetMouseButton(1)) return Vector2.zero;
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 3f;
#elif ENABLE_INPUT_SYSTEM
            if (Mouse.current == null || !Mouse.current.rightButton.isPressed) return Vector2.zero;
            return Mouse.current.delta.ReadValue() * 0.15f;
#else
            return Vector2.zero;
#endif
        }

        public static bool HasGyro()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            return SystemInfo.supportsGyroscope;
#elif ENABLE_INPUT_SYSTEM
            return AttitudeSensor.current != null;
#else
            return false;
#endif
        }

        public static void EnableGyro()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (SystemInfo.supportsGyroscope) Input.gyro.enabled = true;
#elif ENABLE_INPUT_SYSTEM
            if (AttitudeSensor.current != null) InputSystem.EnableDevice(AttitudeSensor.current);
#endif
        }

        /// <summary>Device attitude in Unity's convention, before the screen-orientation fix.</summary>
        public static Quaternion GyroAttitude()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            var q = Input.gyro.attitude;
#elif ENABLE_INPUT_SYSTEM
            var q = AttitudeSensor.current != null ? AttitudeSensor.current.attitude.ReadValue() : Quaternion.identity;
#else
            var q = Quaternion.identity;
#endif
            // right-handed device frame -> Unity left-handed frame
            return Quaternion.Euler(90f, 0f, 0f) * new Quaternion(q.x, q.y, -q.z, -q.w);
        }
    }
}
