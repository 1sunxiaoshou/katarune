using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Katarune.Avatar
{
    [Serializable] public sealed class AvatarCharacterPackage : AvatarCapabilityDeclaration
    {
        public int descriptorVersion;
        public string id;
        public string version;
        public string model;
        public bool prefab;
        public string bodyType;
        public string originalMotionJson;
        public AvatarOptionValue[] options;
        public string entrance;
        public string[] programActionIds;
        public AvatarPackageBody body;
        public AvatarPackageIdle idle;
        public AvatarPackageAction[] actions;
        public AvatarActionBinding[] bindings;
    }
    [Serializable] public sealed class AvatarPackageBody
    {
        public float standingRootY, height, radius;
        public AvatarPackageWalk walk;
        public AvatarPackageWalk[] gaits;
        public AvatarPackageGrounding grounding;
    }
    [Serializable] public sealed class AvatarPackageWalk
    {
        public string action;
        public float metersPerSecond;
        public AvatarPackageStride stride;
    }
    [Serializable] public sealed class AvatarPackageStride
    {
        public float cycleMeters;
    }
    [Serializable] public sealed class AvatarPackageGrounding
    {
        public float ankleHeight, maxPelvisOffset;
        public AvatarPackageStance[] poses;
    }
    [Serializable] public sealed class AvatarPackageStance
    {
        public string action;
        public float left, right;
    }
    [Serializable] public sealed class AvatarOptionValue
    {
        public string key, value;
    }
    [Serializable] public sealed class AvatarOptionChange
    {
        public string packageId;
        public AvatarOptionValue[] options;
    }
    [Serializable] public sealed class AvatarActionChange
    {
        public string packageId, actionId;
        public bool enabled, shared;
        public AvatarPackageAction action;
    }
    [Serializable] public sealed class AvatarPackageAction
    {
        public string id;
        public string name;
        public string description;
        public string key;
        public AvatarPackagePlayback playback;

    }
    [Serializable] public sealed class AvatarInteractionTiming
    {
        public float startBlend, loopAt, loopBlend, loopOffset, exitBlend, exitOffset, returnAt, returnBlend;
    }

    [Serializable] public sealed class AvatarPackagePlayback
    {
        public string kind;
        public string motion;
        public string enter;
        public string exit;
        public float blendSeconds = .2f;
        public AvatarInteractionTiming interaction;
        public string layer;
        public string blending;
        public string reference;
        public string motionSha256, enterSha256, exitSha256, referenceSha256;

        public string BundleHash(string path) => path == motion ? motionSha256 :
            path == enter ? enterSha256 : path == exit ? exitSha256 : path == reference ? referenceSha256 : null;

        public string audio;
        public string subtitles;
        public AvatarPackageCamera camera;
        // JsonUtility can materialize an omitted nested class as an empty object.
        public bool HasCamera => !string.IsNullOrEmpty(camera?.kind) || !string.IsNullOrEmpty(camera?.file) || (camera?.keys?.Length ?? 0) > 0;
    }
    [Serializable] public sealed class AvatarPackageIdle
    {
        public string @base;
        public string[] variations;
    }
    [Serializable] public sealed class AvatarActionBinding
    {
        public string role;
        public string actionId;
    }
    [Serializable] public sealed class AvatarPackageCamera
    {
        public string kind;
        public string file;
        public float referenceHeight;
        public string animation;
        public AvatarCameraShot[] shots;
        public AvatarDanceCameraCue[] keys;
    }
    [Serializable] public sealed class AvatarCameraShot
    {
        public float at;
        public string node;
    }
    [Serializable] public sealed class AvatarDanceCameraCue
    {
        public float at;
        public string view;
    }
    public static class AvatarCameraViews
    {
        public static bool IsSupported(string view) =>
            view == "fullbody" || view == "center" || view == "closeup" ||
            view == "overhead" || view == "side";
    }
    public interface IAvatarDanceRuntime
    {
        bool DanceActive { get; }
        string DanceError { get; }
        AvatarPackagePlayback GetDancePlayback(string actionId);
        void BeginDance(string actionId);
        void SampleDance(string actionId, float seconds);
        void EndDance(bool immediate = false);
    }
    public interface IAvatarActionControl
    {
        bool FinishAction(string actionId, bool completeCycle = false);
        string CurrentInstanceId { get; }
        PerformanceInstanceState? GetActionState(string instanceId);
        string GetActionInstanceId(string actionId);
        bool CancelAction(string actionId);
    }
    public interface IAvatarPackageRuntime
    {
        Task<AvatarLoadResult> LoadPackageAsync(AvatarCharacterPackage package, CancellationToken cancellationToken = default);
        Task UpdateActionAsync(AvatarActionChange change, CancellationToken cancellationToken = default);
        void UpdateOptions(AvatarOptionChange change);
        Task ValidatePackageAsync(AvatarCharacterPackage package, CancellationToken cancellationToken = default);
    }
    public interface IAvatarMotionCatalog { IReadOnlyList<AvatarActionInfo> AvailableActions { get; } }
}
