using UnityEngine;

namespace Katarune.Avatar
{
    // The character's authored accessory idle is independent of the shared body idle.
    [DisallowMultipleComponent]
    public sealed class PrefabAccessoryMotion : MonoBehaviour
    {
        public AvatarSourceTracks standby;
    }
}
