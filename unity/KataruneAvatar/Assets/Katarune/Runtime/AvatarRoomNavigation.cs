using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Katarune.Avatar
{
    // The room owns static colliders. Build on first use for this capsule, and let
    // the floating capsule remain the sole authority on movement and collisions.
    internal sealed class AvatarRoomNavigation : IDisposable
    {
        private readonly NavMeshPath _path = new();
        private readonly NavMeshData _data;
        private NavMeshDataInstance _instance;
        private Vector3[] _corners;
        private int _next;
        private float _wait, _stalled, _best;
        internal bool Roaming { get; private set; }
        internal bool Following => _corners != null;
        internal bool Ready => _instance.valid;

        internal AvatarRoomNavigation(Transform world, CapsuleCollider body)
        {
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(world, ~(1 << AvatarImmersiveBackdrop.FootSurfaceLayer),
                NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var bounds = new Bounds(body.bounds.center, body.bounds.size);
            foreach (var source in sources)
                if (source.component is Collider collider) bounds.Encapsulate(collider.bounds);
            if (sources.Count == 0) return;
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentHeight = body.center.y + body.height * .5f;
            settings.agentRadius = body.radius + .04f;
            settings.agentClimb = body.center.y - body.height * .5f;
            settings.agentSlope = 45f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = Mathf.Min(.04f, body.radius / 4f);
            settings.minRegionArea = .1f;
            bounds.Expand(.4f);
            _data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (_data != null) _instance = NavMesh.AddNavMeshData(_data);
        }

        internal void Stop()
        {
            Roaming = false;
            _corners = null;
            _wait = 0f;
        }

        internal void ToggleRoaming()
        {
            var next = !Roaming;
            Stop();
            Roaming = Ready && next;
        }

        internal bool WalkTo(Vector3 start, Vector3 goal)
        {
            Stop();
            return Route(start, goal);
        }

        private bool Route(Vector3 start, Vector3 goal)
        {
            if (!Ready || !NavMesh.SamplePosition(start, out var from, .45f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(goal, out var to, .32f, NavMesh.AllAreas) ||
                !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, _path) ||
                _path.status != NavMeshPathStatus.PathComplete) return false;
            var points = _path.corners;
            if (points.Length < 2) return false;
            _corners = points;
            _next = 1;
            _best = float.PositiveInfinity;
            _stalled = 0f;
            return true;
        }

        internal Vector3 Advance(Vector3 position, float dt)
        {
            if (Roaming && !Following && (_wait -= dt) <= 0f)
            {
                _wait = UnityEngine.Random.Range(1.5f, 4f);
                for (var i = 0; i < 12; i++)
                {
                    var offset = UnityEngine.Random.insideUnitCircle * 3f;
                    if (offset.sqrMagnitude >= 1f && Route(position, position + new Vector3(offset.x, 0, offset.y))) break;
                }
            }
            while (Following)
            {
                var delta = Vector3.ProjectOnPlane(_corners[_next] - position, Vector3.up);
                var distance = delta.magnitude;
                if (distance <= .1f)
                {
                    if (++_next == _corners.Length) _corners = null;
                    _best = float.PositiveInfinity;
                    _stalled = 0f;
                    continue;
                }
                if (distance < _best - .01f) { _best = distance; _stalled = 0f; }
                else if ((_stalled += dt) > .8f) { _corners = null; break; }
                return delta.normalized;
            }
            return Vector3.zero;
        }

        public void Dispose()
        {
            Stop();
            if (_instance.valid) _instance.Remove();
            if (_data != null) UnityEngine.Object.Destroy(_data);
        }
    }
}
