using UnityEngine;

namespace Katarune.Avatar
{
    // Quantize only the pose. Exit times, transition weights and physics keep their clocks.
    internal static class AnimatorFrame
    {
        internal const string Parameter = "FrameTime";
        internal const string Resource = "MotionFrame";
        internal static readonly int Id = Animator.StringToHash(Parameter);

        internal static float Seconds(float seconds, float rate)
        {
            // Nearest source frame, with exact half frames going forward.
            return Mathf.Floor(seconds * rate + .5f) / rate;
        }
    }
}
