using System;

namespace Wave4H.TimelineLoop
{
    public static class LoopBoundary
    {
        public const float Window = 0.1f;
        private const float Epsilon = 0.0001f;

        // Timeline advances by scaled time. Only a crossing can count as a rewind.
        public static bool IsRewind(float previous, float current, float elapsed,
            float start, float back, float duration)
        {
            float projected = previous + elapsed;
            if (!(elapsed >= 0f && projected < duration - Epsilon))
                throw new InvalidOperationException("Invalid clock or possible end-of-timeline wrap.");
            if (!(current >= start - Epsilon && current <= back + Epsilon))
                throw new InvalidOperationException("Playback escaped the marker range.");
            if (current + Epsilon >= previous)
            {
                if (projected > back + Epsilon || Math.Abs(current - projected) > Epsilon)
                    throw new InvalidOperationException("Missed marker or unexpected timeline advance.");
                return false;
            }
            if (projected < back - Epsilon || projected > back + Window + Epsilon ||
                Math.Abs(current - start) > Epsilon)
                throw new InvalidOperationException("Rewind did not match LoopBack to LoopStart.");
            return true;
        }
    }
}
