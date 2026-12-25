using System;
using UnityEngine;

namespace Katarune.Avatar
{
    // Integral of the fraction of incoming speed above the target gait.
    [Serializable]
    public sealed class BrakeCurve
    {
        public string action;
        public AnimationCurve response;
        public float duration;
        internal float Duration => duration;
        internal float Travel(float seconds) => response.Evaluate(Mathf.Clamp(seconds, 0f, duration));
    }
}
