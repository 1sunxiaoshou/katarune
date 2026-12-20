using System.IO;
using System.Linq;
using MagicaCloth2;
using UniHumanoid;
using UnityEngine;
using UnityEngine.Scripting;

[assembly: AlwaysLinkAssembly]

namespace Katarune.Avatar
{
    internal sealed class MagicaClothAdapter : IPrefabClothAdapter
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterRuntime() => PrefabClothBridge.Register(new MagicaClothAdapter());

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditor() => PrefabClothBridge.Register(new MagicaClothAdapter());
#endif

        public bool IsAllowedComponent(Component component, GameObject root) =>
            component is MagicaCloth or MagicaCapsuleCollider or MagicaSphereCollider or MagicaPlaneCollider;

        public void ValidateComponent(Component component, GameObject root)
        {
            if (component is MagicaCloth cloth)
            {
                var data = cloth.SerializeData;
                if (data == null)
                    throw new InvalidDataException($"MagicaCloth 配置缺失：{cloth.name}");

                switch (data.clothType)
                {
                    case ClothProcess.ClothType.BoneCloth:
                    case ClothProcess.ClothType.BoneSpring:
                        if (data.rootBones == null || data.rootBones.Count == 0 || data.rootBones.All(b => !b))
                            throw new InvalidDataException($"MagicaCloth 缺少有效的骨骼根节点：{cloth.name}");
                        foreach (var bone in data.rootBones)
                        {
                            if (bone && !bone.IsChildOf(root.transform))
                                throw new InvalidDataException($"MagicaCloth 引用了人物外部骨骼：{cloth.name}/{bone.name}");
                        }
                        break;
                    case ClothProcess.ClothType.MeshCloth:
                        if (data.sourceRenderers == null || data.sourceRenderers.Count == 0 || data.sourceRenderers.All(r => !r))
                            throw new InvalidDataException($"MagicaCloth 缺少有效的源网格渲染器：{cloth.name}");
                        foreach (var renderer in data.sourceRenderers)
                        {
                            if (renderer && !renderer.transform.IsChildOf(root.transform))
                                throw new InvalidDataException($"MagicaCloth 引用了人物外部渲染器：{cloth.name}/{renderer.name}");
                        }
                        break;
                }

                var colliders = data.colliderCollisionConstraint?.colliderList;
                if (colliders != null)
                {
                    foreach (var collider in colliders)
                    {
                        if (collider && !collider.transform.IsChildOf(root.transform))
                            throw new InvalidDataException($"MagicaCloth 引用了人物外部碰撞体：{cloth.name}/{collider.name}");
                    }
                }

                foreach (var target in cloth.GetUsedTransform())
                {
                    if (target && !target.IsChildOf(root.transform))
                        throw new InvalidDataException($"MagicaCloth 引用了人物外部节点：{cloth.name}/{target.name}");
                }
                return;
            }

            if (component is ColliderComponent bodyCollider && bodyCollider.symmetryTarget &&
                !bodyCollider.symmetryTarget.IsChildOf(root.transform))
            {
                throw new InvalidDataException($"MagicaCloth 碰撞体对称目标超出人物范围：{bodyCollider.name}");
            }
        }

        public void ResetCloth(GameObject root)
        {
            if (!root) return;
            foreach (var cloth in root.GetComponentsInChildren<MagicaCloth>(true))
                cloth.ResetCloth();
        }

        public void AttachBodyColliders(Humanoid human, float height)
        {
            if (!human || height <= 0f) return;

            AttachSphere(human.Head, "MC2_Head", height * .061f);
            AttachCapsule(human.Spine, human.Chest, "MC2_Spine", height * .062f);
            AttachCapsule(human.Chest, human.Neck, "MC2_Chest", height * .066f);
            AttachCapsule(human.LeftUpperLeg, human.LeftLowerLeg, "MC2_LeftUpperLeg", height * .047f);
            AttachCapsule(human.RightUpperLeg, human.RightLowerLeg, "MC2_RightUpperLeg", height * .047f);
            AttachCapsule(human.LeftLowerLeg, human.LeftFoot, "MC2_LeftLowerLeg", height * .032f);
            AttachCapsule(human.RightLowerLeg, human.RightFoot, "MC2_RightLowerLeg", height * .032f);
            AttachLimbCapsule(human.LeftUpperArm, human.LeftLowerArm, "MC2_LeftUpperArm");
            AttachLimbCapsule(human.LeftLowerArm, human.LeftHand, "MC2_LeftLowerArm");
            AttachLimbCapsule(human.RightUpperArm, human.RightLowerArm, "MC2_RightUpperArm");
            AttachLimbCapsule(human.RightLowerArm, human.RightHand, "MC2_RightLowerArm");
        }

        private static void AttachSphere(Transform bone, string name, float worldRadius)
        {
            if (!bone || worldRadius <= 0f) return;
            var node = new GameObject(name);
            node.transform.SetParent(bone, false);
            var scale = Mathf.Max(.001f, Mathf.Abs(node.transform.lossyScale.x));
            var collider = node.AddComponent<MagicaSphereCollider>();
            collider.SetSize(worldRadius / scale);
            collider.DataValidate();
        }

        private static void AttachLimbCapsule(Transform start, Transform end, string name)
        {
            if (!start || !end) return;
            var distance = Vector3.Distance(start.position, end.position);
            if (distance < .001f) return;
            AttachCapsule(start, end, name, distance * .17f);
        }

        private static void AttachCapsule(Transform start, Transform end, string name, float worldRadius)
        {
            if (!start || !end || worldRadius <= 0f) return;
            var span = end.position - start.position;
            var distance = span.magnitude;
            if (distance < .001f) return;

            var node = new GameObject(name);
            node.transform.SetParent(start, false);
            node.transform.position = (start.position + end.position) * .5f;
            node.transform.rotation = Quaternion.FromToRotation(Vector3.up, span);
            var scale = Mathf.Max(.001f, Mathf.Abs(node.transform.lossyScale.x));
            var localRadius = worldRadius / scale;
            var localLength = distance / scale + 2f * localRadius;
            var collider = node.AddComponent<MagicaCapsuleCollider>();
            collider.direction = MagicaCapsuleCollider.Direction.Y;
            collider.alignedOnCenter = true;
            collider.SetSize(localRadius, localRadius, localLength);
            collider.DataValidate();
        }
    }
}
