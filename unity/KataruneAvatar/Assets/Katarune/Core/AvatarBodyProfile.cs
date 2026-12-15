using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Katarune.Avatar
{
    // Resolve creator keys once. Runtime motion and collision use the same action identities.
    internal sealed class AvatarBodyProfile
    {
        internal AvatarPackageBody Body { get; }
        internal AvatarPackageGrounding Grounding { get; }
        internal bool CanMove => _gaits.Count != 0;
        internal string WalkActionId { get; }
        internal string RunActionId { get; }
        internal string SprintActionId { get; }
        private readonly string _jumpId, _jumpWalkId, _jumpRunId, _jumpSprintId;
        private readonly Dictionary<string, AvatarPackageWalk> _gaits = new(StringComparer.Ordinal);
        private readonly Dictionary<string, AvatarPackageStance> _poses = new(StringComparer.Ordinal);
        private readonly AvatarPackageStance _idle = new() { left = 1, right = 1 };

        internal AvatarPackageWalk Gait(string id) =>
            id != null && _gaits.TryGetValue(id, out var gait) ? gait : null;

        internal AvatarPackageStance Stance(string id) =>
            id == null ? _idle : _poses.TryGetValue(id, out var pose) ? pose : null;

        internal string JumpActionId(string activeGaitId)
        {
            if (activeGaitId != null)
            {
                if (activeGaitId == SprintActionId && _jumpSprintId != null) return _jumpSprintId;
                if (activeGaitId == RunActionId && _jumpRunId != null) return _jumpRunId;
                if (activeGaitId == WalkActionId && _jumpWalkId != null) return _jumpWalkId;
            }
            return _jumpId;
        }

        // JsonUtility can materialize omitted nested classes with all fields at their defaults.
        private static bool HasStride(AvatarPackageStride stride) =>
            stride != null && (stride.cycleMeters != 0 || stride.left?.Length > 0 || stride.right?.Length > 0);
        private static bool ValidContact(float[] times) =>
            times?.Length == 2 && times[0] >= 0 && times[0] <= 1 && times[1] >= 0 && times[1] <= 1 &&
            times[0] != times[1] && Math.Abs(times[1] - times[0]) < 1;

        internal AvatarBodyProfile(AvatarCharacterPackage package)
        {
            string FindJump(string key) => package.actions?.FirstOrDefault(a =>
                a?.key == key && a.playback?.kind == "oneShot" &&
                (string.IsNullOrEmpty(a.playback.layer) || a.playback.layer == "body") &&
                a.playback.blending != "additive")?.id;
            _jumpId = FindJump("jump");
            _jumpWalkId = FindJump("jump-walk");
            _jumpRunId = FindJump("jump-run");
            _jumpSprintId = FindJump("jump-sprint");

            var body = package.body;
            if (body == null) return;
            var walk = body.walk;
            var hasWalk = walk != null && (!string.IsNullOrEmpty(walk.action) || walk.metersPerSecond != 0 || HasStride(walk.stride));
            var feet = body.grounding;
            var hasFeet = feet != null && (feet.ankleHeight != 0 || feet.heel != 0 || feet.toe != 0 ||
                feet.halfWidth != 0 || feet.toeLift != 0 || feet.maxPelvisOffset != 0 || feet.poses?.Length > 0);
            if (body.height == 0 && body.radius == 0 && body.standingRootY == 0 && !hasWalk &&
                !hasFeet && !(body.gaits?.Length > 0)) return;
            if (!(body.standingRootY >= -2 && body.standingRootY <= 2 &&
                  body.height >= .4f && body.height <= 2.5f && body.radius >= .08f &&
                  body.radius <= .5f && body.radius * 2 < body.height))
                throw new InvalidDataException("人物包的站姿或碰撞体尺寸无效。");
            Body = body;
            if (body.gaits?.Length > 16) throw new InvalidDataException("人物包的步态过多。");
            string walkId = null;
            if (hasWalk) walkId = AddGait(walk, 3f);
            foreach (var gait in body.gaits ?? Array.Empty<AvatarPackageWalk>()) AddGait(gait, 8f);
            if (_gaits.Count > 0)
            {
                var ordered = _gaits.OrderBy(pair => pair.Value.metersPerSecond).ToArray();
                string GaitByKey(string key) => _gaits.FirstOrDefault(pair => pair.Value.action == key).Key;
                WalkActionId = walkId ?? GaitByKey("walk") ?? ordered[0].Key;
                SprintActionId = GaitByKey("sprint") ?? ordered[^1].Key;
                RunActionId = GaitByKey("run") ??
                    ordered.FirstOrDefault(pair => pair.Key != WalkActionId && pair.Value.metersPerSecond > _gaits[WalkActionId].metersPerSecond).Key ??
                    WalkActionId;
            }

            if (!hasFeet) return;
            if (!(feet.ankleHeight >= .01f && feet.ankleHeight <= .35f && feet.heel >= 0 && feet.heel <= .18f &&
                  feet.toe >= .02f && feet.toe <= .4f && feet.halfWidth >= .01f && feet.halfWidth <= .14f &&
                  feet.toeLift >= 0 && feet.toeLift <= .12f && feet.toeLift < feet.ankleHeight &&
                  feet.maxPelvisOffset >= .01f && feet.maxPelvisOffset <= .25f) || feet.poses?.Length > 256)
                throw new InvalidDataException("人物包的鞋底或骨盆校准无效。");
            Grounding = feet;
            foreach (var pose in feet.poses ?? Array.Empty<AvatarPackageStance>())
            {
                var action = BodyAction(pose?.action);
                if (action == null || !(pose.left >= 0 && pose.left <= 1 && pose.right >= 0 && pose.right <= 1))
                    throw new InvalidDataException("人物包的站姿动作或接地权重无效。");
                _poses.Add(action.id, pose);
            }

            AvatarPackageAction BodyAction(string key)
            {
                if (string.IsNullOrEmpty(key)) return null;
                var action = package.actions?.FirstOrDefault(a => a.key == key);
                if (action == null || action.id == package.idle?.@base || _poses.ContainsKey(action.id) ||
                    _gaits.ContainsKey(action.id) || action.playback.kind == "performance" ||
                    (!string.IsNullOrEmpty(action.playback.layer) && action.playback.layer != "body") ||
                    action.playback.blending == "additive") return null;
                return action;
            }

            string AddGait(AvatarPackageWalk gait, float limit)
            {
                var action = BodyAction(gait?.action);
                if (action == null || !(gait.metersPerSecond >= .1f && gait.metersPerSecond <= limit) ||
                    action.playback.kind != "loop" || !string.IsNullOrEmpty(action.playback.enter) ||
                    !string.IsNullOrEmpty(action.playback.exit))
                    throw new InvalidDataException("人物包的行走动作或速度无效。");
                var stride = gait.stride;
                if (HasStride(stride) && (!(stride.cycleMeters >= .1f && stride.cycleMeters <= 8f) ||
                    !ValidContact(stride.left) || !ValidContact(stride.right)))
                    throw new InvalidDataException("人物包的步幅或支撑区间无效。");
                _gaits.Add(action.id, gait);
                return action.id;
            }
        }
    }
}
