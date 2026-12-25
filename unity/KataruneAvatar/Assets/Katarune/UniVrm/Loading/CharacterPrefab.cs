using System.IO;
using System.Linq;
using UniHumanoid;
using UniVRM10;
using UnityEngine;

namespace Katarune.Avatar
{
    // Both Editor and Player check the same inactive template before instantiation.
    internal static class CharacterPrefab
    {
        internal const string Address = "character";

        internal static void Validate(GameObject root)
        {
            if (!root || root.activeSelf || !root.TryGetComponent<Humanoid>(out var human))
                throw new InvalidDataException("人物 Prefab 必须停用且包含 Humanoid 映射。");
            if (!human.Hips || !human.Head || !human.LeftFoot || !human.RightFoot)
                throw new InvalidDataException("人物骨架缺少必要节点。");

            var vrm = root.GetComponent<Vrm10Instance>();
            var original = root.GetComponent<OriginalAvatarBinding>();
            if (original)
            {
                if (vrm || root.GetComponent<Animator>() || root.GetComponent<PrefabAccessoryMotion>())
                    throw new InvalidDataException("原始 Avatar 不允许同时配置其他姿势驱动。");
                original.Validate(human);
            }
            if (root.TryGetComponent<KataruneCharacter>(out var config)) config.ValidateBindings(vrm);
            if (vrm && (!vrm.enabled || !vrm.Vrm || !root.GetComponent<Animator>()))
                throw new InvalidDataException("VRM Prefab 缺少有效的 VRM 绑定或 Animator。");
            var components = root.GetComponentsInChildren<Component>(true);
            foreach (var component in components)
            {
                if (!component) throw new InvalidDataException("人物 Prefab 包含丢失的组件。");
                if (component is Transform or SkinnedMeshRenderer or MeshFilter or MeshRenderer || component == human || component == config || component == original)
                    continue;
                if (component.gameObject == root && component is PrefabLocomotion movement)
                {
                    PrefabLocomotion.For(movement.form);
                    continue;
                }
                if (!vrm && component.gameObject == root && component is PrefabAccessoryMotion accessories)
                {
                    if (!accessories.standby)
                        throw new InvalidDataException("缺少人物衣发待机动画。");
                    accessories.standby.Validate(0f);
                    continue;
                }
                if (!vrm && component.gameObject == root && component is PrefabProps props)
                {
                    props.Validate(human.Hips);
                    continue;
                }
                if (vrm)
                {
                    if (component == vrm || component is VRM10SpringBoneJoint or VRM10SpringBoneCollider or VRM10SpringBoneColliderGroup)
                        continue;
                    if (component is Animator animator && animator.gameObject == root && !animator.runtimeAnimatorController)
                        continue;
                }
                else if (!original && PrefabClothBridge.IsAllowedComponent(component, root))
                {
                    PrefabClothBridge.ValidateComponent(component, root);
                    continue;
                }
                throw new InvalidDataException($"人物 Prefab 不支持组件 {component.GetType().Name} ({component.name})。");
            }

            if (!components.OfType<SkinnedMeshRenderer>().Any(s => s.sharedMesh))
                throw new InvalidDataException("人物缺少蒙皮网格。");
            foreach (var renderer in components.OfType<Renderer>())
                foreach (var material in renderer.sharedMaterials)
                    if (!material || !material.shader || material.shader.name == "Hidden/InternalErrorShader" ||
                        material.shader.name == "VRM10/MToon10")
                        throw new InvalidDataException($"请检查 {renderer.name} 的材质和 URP 着色器。");
            if (!vrm) return;
            foreach (var spring in vrm.SpringBone.Springs)
                if (spring.Joints.Any(j => !j) || spring.ColliderGroups.Any(g => !g || g.Colliders.Any(c => !c)))
                    throw new InvalidDataException($"弹簧骨骼引用缺失：{spring.Name}");
        }
    }
}
