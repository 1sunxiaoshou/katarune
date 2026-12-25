using System;
using UnityEngine;

namespace Katarune.Avatar
{
    internal static class AvatarModelGeometry
    {
        internal static Vector3 MeasurePortraitTarget(Transform avatar, Bounds bounds)
        {
            var height = Mathf.Max(.1f, bounds.size.y);
            foreach (var animator in avatar.GetComponentsInChildren<Animator>(true))
            {
                if (animator.avatar == null || !animator.isHuman) continue;
                var left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
                var right = animator.GetBoneTransform(HumanBodyBones.RightEye);
                if (left == null && right == null) continue;
                var eyes = left != null && right != null ? (left.position + right.position) * .5f
                    : (left != null ? left.position : right.position);
                // Cache the resting eye position: idle motion must not make the camera chase the head.
                eyes.y = Mathf.Clamp(eyes.y - height * .05f, bounds.min.y + height * .4f, bounds.max.y);
                return eyes;
            }
            return new Vector3(bounds.center.x, bounds.min.y + height * .68f, bounds.center.z);
        }

        internal static Bounds MeasureBounds(GameObject avatar)
        {
            var renderers = avatar.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("The avatar contains no renderers.");
            var bounds = RestBounds(renderers[0]);
            for (var index = 1; index < renderers.Length; index += 1)
                bounds.Encapsulate(RestBounds(renderers[index]));
            return bounds;
        }

        // Spring bones can update before the asynchronous import returns. The mesh's
        // bind-pose bounds stay constant, unlike a skinned renderer's culling bounds.
        private static Bounds RestBounds(Renderer renderer)
        {
            if (renderer is not SkinnedMeshRenderer skin || skin.sharedMesh == null) return renderer.bounds;
            var local = skin.sharedMesh.bounds;
            var matrix = skin.transform.localToWorldMatrix;
            var world = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (var corner = 0; corner < 8; corner++)
            {
                var point = new Vector3(
                    (corner & 1) == 0 ? local.min.x : local.max.x,
                    (corner & 2) == 0 ? local.min.y : local.max.y,
                    (corner & 4) == 0 ? local.min.z : local.max.z);
                world.Encapsulate(matrix.MultiplyPoint3x4(point));
            }
            return world;
        }

        internal static void SetLayerRecursively(GameObject root, int layer)
        {
            if (root == null || layer < 0) return;
            root.layer = layer;
            foreach (Transform child in root.transform) SetLayerRecursively(child.gameObject, layer);
        }
    }
}
