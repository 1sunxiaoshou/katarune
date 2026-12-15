using System;
using UnityEngine;

namespace Katarune.Avatar
{
    // Serialized with the character. Runtime playback does not depend on source bone names.
    [DisallowMultipleComponent]
    public sealed class PrefabSpringProfile : MonoBehaviour
    {
        public enum Kind { Hair, Skirt, Ribbon }

        [Serializable]
        public struct Response
        {
            public float drag, stiffness;
            public float movingDrag, movingStiffness;
        }

        [Serializable]
        public struct Chain
        {
            public Kind kind;
            public Transform[] joints;
            public Transform hemBone;
            public Vector3 localHem;
            public float stiffness;
            public Response[] responses;
            public float blendIn, blendOut;
            [Range(0, 1)] public float drag;
            [Range(1, 80)] public float limitDegrees;
            public float radius;
        }

        [Serializable]
        public struct Volume
        {
            public Transform bone;
            public Vector3 localEnd;
            public float radius;
        }

        public int sourceRoots;
        public Chain[] chains;
        public Volume[] volumes;
    }
}
