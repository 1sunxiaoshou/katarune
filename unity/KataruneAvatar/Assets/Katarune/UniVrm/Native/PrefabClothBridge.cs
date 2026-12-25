using UniHumanoid;
using UnityEngine;

namespace Katarune.Avatar
{
    public interface IPrefabClothAdapter
    {
        bool IsAllowedComponent(Component component, GameObject root);
        void ValidateComponent(Component component, GameObject root);
        void ResetCloth(GameObject root);
        void AttachBodyColliders(Humanoid human, float height);
    }

    public static class PrefabClothBridge
    {
        private static IPrefabClothAdapter _adapter;

        public static bool Available => _adapter != null;

        public static void Register(IPrefabClothAdapter adapter) => _adapter = adapter;

        internal static bool IsAllowedComponent(Component component, GameObject root) =>
            _adapter != null && _adapter.IsAllowedComponent(component, root);

        internal static void ValidateComponent(Component component, GameObject root) =>
            _adapter?.ValidateComponent(component, root);

        internal static void ResetCloth(GameObject root) =>
            _adapter?.ResetCloth(root);

        public static void AttachBodyColliders(Humanoid human, float height) =>
            _adapter?.AttachBodyColliders(human, height);
    }
}
