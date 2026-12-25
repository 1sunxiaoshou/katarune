using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    // A developer selects the shared motion set at import time. Never infer it
    // from a character name or mesh bounds (hats and shoes change both).
    [DisallowMultipleComponent]
    public sealed class PrefabLocomotion : MonoBehaviour
    {
        public enum Form { Lady, Girl, Loli }
        public Form form;

        // Reference gait estimates from VanPyle's flat-track tests (Bilibili
        // opus/601677055059384922). Burst samples are cumulative metres at 50 ms:
        // delta SprintBS.MotionT.z * reference sprint / mean SprintCycle.MotionT.z speed.
        // The 300 ms gameplay cutoff is a tuning choice, not the clip duration.
        internal sealed class Preset : IGaitSpeeds
        {
            string IGaitSpeeds.ProfileName => BodyForm.ToString();
            float IGaitSpeeds.BurstDuration => BurstSeconds;

            // Scales the project's reference travel speeds only. Clips play on their own clock.
            internal const float TravelScale = 5.4f / 4.47f;
            public float Walk { get; private set; }
            public float Run { get; private set; }
            public float Sprint { get; private set; }
            internal readonly float SprintPhase;
            internal Preset WithSpeeds(AvatarBodyProfile profile)
            {
                var copy = (Preset)MemberwiseClone();
                copy.Walk = profile.Gait(profile.WalkActionId)?.metersPerSecond ?? Walk;
                copy.Run = profile.Gait(profile.RunActionId)?.metersPerSecond ?? Run;
                copy.Sprint = profile.Gait(profile.SprintActionId)?.metersPerSecond ?? Sprint;
                return copy;
            }
#if UNITY_EDITOR
            internal void SetPracticeSpeeds(float walk, float run, float sprint)
            {
                Walk = walk;
                Run = run;
                Sprint = sprint;
            }
#endif
            private readonly float[] _burst;
            internal readonly Form BodyForm;
            internal readonly float RunExitPhase;
            internal const float BurstSeconds = .30f;

            internal Preset(Form form, float walk, float run, float sprint, float phase, float[] burst,
                int runFrame)
            {
                Walk = walk;
                Run = run * TravelScale;
                Sprint = sprint * TravelScale;
                // Nearest left/right foot pose in SprintCycle at the 300 ms handoff.
                SprintPhase = phase;
                _burst = burst;
                BodyForm = form;
                RunExitPhase = runFrame / 41f;
            }

            private static float Sample(float[] values, float phase)
            {
                float index = Mathf.Clamp01(phase) * (values.Length - 1);
                int i = Mathf.Min((int)index, values.Length - 2);
                return Mathf.Lerp(values[i], values[i + 1], index - i);
            }

            public float Distance(float seconds) => Sample(_burst, seconds / BurstSeconds);

        }

        // Exit phase aligns the last SprintToRun foot pose with RunCycle.
        private static readonly Preset Lady = new(Form.Lady, 1.05f, 4.84f, 6.08f, 22f/29f,
            new[] { 0f, .3436f, .7224f, 1.1995f, 1.7352f, 2.2545f, 2.7251f }, 32);
        private static readonly Preset Girl = new(Form.Girl, .98f, 4.47f, 5.69f, 22f/29f,
            new[] { 0f, .3352f, .7005f, 1.1193f, 1.6201f, 2.0815f, 2.5325f }, 32);
        private static readonly Preset Loli = new(Form.Loli, .85f, 4.09f, 5.47f, 20f/29f,
            new[] { 0f, .1441f, .4800f, .9524f, 1.4696f, 2.0429f, 2.5752f }, 0);

        internal static Preset For(Form value) => value switch
        {
            Form.Lady => Lady,
            Form.Girl => Girl,
            Form.Loli => Loli,
            _ => throw new InvalidDataException("Unknown locomotion form")
        };
    }
}
