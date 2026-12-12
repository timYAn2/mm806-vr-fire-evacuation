// Global quality tier. High: every effect. Low: the phone fallback (fewer particles, no fire shadow,
// no glow sprites, no colour grade). Switched from the facilitator panel; effects listen to Changed.
using System;

namespace MM806.Runtime
{
    public static class Quality
    {
        static bool high = true;
        public static event Action Changed;

        public static bool High
        {
            get { return high; }
            set { if (high == value) return; high = value; if (Changed != null) Changed(); }
        }
    }
}
