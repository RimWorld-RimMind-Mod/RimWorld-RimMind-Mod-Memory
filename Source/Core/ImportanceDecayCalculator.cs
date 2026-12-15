using System;

namespace RimMind.Memory.Core
{
    public static class ImportanceDecayCalculator
    {
        public static float Decay(float importance, float rate)
        {
            if (float.IsNaN(importance) || float.IsInfinity(importance) || importance <= 0f)
                return 0f;
            float clampedRate = float.IsNaN(rate) || float.IsInfinity(rate)
                ? 0f
                : Math.Max(0f, Math.Min(1f, rate));
            return Math.Max(0f, importance * (1f - clampedRate));
        }

        public static bool ShouldRemove(float importance, float threshold)
        {
            return importance < threshold;
        }
    }
}
