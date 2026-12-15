// Adapted from Wafflus, copyright (c) 2022 Gustavo Vieira. See StreamingAssets/Wafflus-LICENSE.md.
using UnityEngine;

namespace Katarune.Avatar
{
    // PlayerSO and SlopeData, with package-specific gait speeds supplied by AvatarBodyProfile.
    [CreateAssetMenu(menuName = "Katarune/Room Movement Profile")]
    public sealed class RoomMovementProfile : ScriptableObject
    {
        [Range(.01f, .4f)] public float stepHeightPercentage = .25f;
        [Range(1f, 50f)] public float stepReachForce = 25f;
        [Min(.01f)] public float rotationTime = .14f;
        [Min(.01f)] public float dashRotationTime = .02f;
        [Min(.1f)] public float baseSpeed = 5f;
        public float walkModifier = .225f, sprintModifier = 1.7f, dashModifier = 2f;
        public float runToWalkTime = .5f;
        // Tuning for native locomotion sets. Generic avatars retain the floating motor defaults.
        [Range(0f, 2f)] public float brakeInertia = 1f;
        [Range(.25f, 2f)] public float brakePlayback = 1f;
        [Range(.01f, .5f)] public float brakeBlendSeconds = .16f;
        [Min(0f)] public float burstCooldown = .8f;
        [Min(1f)] public float runTurnRate = 720f, sprintTurnRate = 420f;
        [Min(.1f)] public float jumpHeight = 1.35f, jumpGravity = 22f;
        [Min(1)] public int consecutiveDashesLimit = 2;
        [Min(0f)] public float consecutiveWindow = 1f;
        [Min(0f)] public float dashCooldown = 1.75f;
        public float jumpForce = 5f, weakJump = 1f, mediumJump = 3.5f, strongJump = 5f;
        public float jumpDeceleration = 1.5f;
        // Seconds to accelerate from rest to the airborne speed cap, or brake
        // from that cap to rest. Keep vertical motion independent of steering.
        [Min(.01f)] public float airControlSeconds = .2f;
        [Min(.01f)] public float airBrakeSeconds = .2f;
        public AnimationCurve uphillJump = new(new Keyframe(0,1), new Keyframe(20,.75f),
            new Keyframe(35.1f,.5f), new Keyframe(75.1f,1));
        public AnimationCurve downhillJump = new(new Keyframe(0,1), new Keyframe(20,.85f), new Keyframe(70.1f,1));
        [Min(1f)] public float fallSpeedLimit = 10f;
        [Min(.1f)] public float hardFallDistance = 3f;
        [Min(1f)] public float lightDeceleration = 5f;
        [Min(1f)] public float mediumDeceleration = 6.5f;
        [Min(1f)] public float hardDeceleration = 5f;
        public AnimationCurve slopeSpeedAngles = new(
            new Keyframe(0f, 1f, -1f / 60f, -1f / 60f),
            new Keyframe(15f, .75f, -1f / 60f, 0f),
            new Keyframe(55.1f, .4f), new Keyframe(65.1f, 0f));
    }
}
