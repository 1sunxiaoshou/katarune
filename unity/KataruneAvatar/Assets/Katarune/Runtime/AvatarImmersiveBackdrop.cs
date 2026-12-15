using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Katarune.Avatar
{
    // Screen backgrounds and optional world-space Prefabs share the avatar camera.
    // The world stays at its authored origin and scale. Only the camera cutaway follows the actor.
    [DefaultExecutionOrder(1000)]
    public sealed class AvatarImmersiveBackdrop : MonoBehaviour
    {
        internal const string DefaultBackgroundId = "film";
        internal string BackgroundId { get; private set; } = DefaultBackgroundId;
        private GameObject _surface;
        private Mesh _mesh;
        private Material _material;
        private float _opacity;
        private float _motionTime;
        private bool _visible;
        private static readonly int StageId = Shader.PropertyToID("_KataruneStage");
        private static readonly int ThirdPersonId = Shader.PropertyToID("_KataruneThirdPerson");
        private bool _thirdPerson;
        internal const int FootSurfaceLayer = 8;
        // A continuous support surface for the capsule and navigation only.
        internal const int StairSupportLayer = 9;
        internal const int VisibleSurfaceMask = Physics.DefaultRaycastLayers & ~(1 << StairSupportLayer);
        private GameObject _world;
        private MeshRenderer _renderer;
        private Vector3 _actorPosition;
        internal Transform ActiveWorld => HasActiveWorld ? _world.transform : null;
        internal bool HasActiveWorld => _world != null && _world.activeSelf;

        internal void SetBackground(string id, GameObject sceneWorld = null)
        {
            if (BackgroundId == id && _material != null) return;

            var entry = AvatarBackgroundCatalog.Find(id);
            var content = Resources.Load<UnityEngine.Object>(entry.Path);
            var prefab = content as GameObject;
            var material = content switch
            {
                Material effect => new Material(effect),
                Texture2D => CreateScreenMaterial(),
                GameObject => CreateScreenMaterial(),
                _ => throw new InvalidOperationException($"背景资源无法加载：{entry.displayName}")
            };
            GameObject world = null;
            try
            {
                if (content is Texture2D picture)
                {
                    material.SetTexture("_Picture", picture);
                    material.SetFloat("_PictureMode", 1f);
                }
                if (prefab != null)
                {
                    world = sceneWorld != null ? sceneWorld : Instantiate(prefab);
                    world.SetActive(false);
                    // Keep fine rug relief for shoe probes. The capsule travels on the flat floor.
                    foreach (var surface in world.GetComponentsInChildren<MeshCollider>(true))
                        if (surface.sharedMesh != null && surface.sharedMesh.name == "Rug")
                            surface.gameObject.layer = FootSurfaceLayer;
                }
                EnsureSurface();
            }
            catch
            {
                Release(world);
                Release(material);
                throw;
            }

            if (_world != null) _world.SetActive(false);
            Release(_world);
            Release(_material);
            _world = world;
            _material = material;
            _renderer.sharedMaterial = material;
            BackgroundId = id;
            Advance(0f);
        }

        private static Material CreateScreenMaterial() => new Material(
            Resources.Load<Shader>(AvatarBackgroundCatalog.ShaderPath)
                ?? throw new InvalidOperationException("背景合成 Shader 缺失。"));

        internal void SetThirdPerson(bool enabled)
        {
            if (_thirdPerson == enabled) return;
            _thirdPerson = enabled;
            Shader.SetGlobalFloat(ThirdPersonId, enabled ? 1f : 0f);
        }

        internal void SetActorPosition(Vector3 position)
        {
            _actorPosition = position;
            UpdateStage();
        }

        private void UpdateStage()
        {
            if (_world == null) return;
            Shader.SetGlobalVector(StageId, new Vector4(_actorPosition.x, 0f, _actorPosition.z, 1f));
            _world.SetActive(_opacity > 0f);
        }

        internal void SetVisible(bool visible)
        {
            if (visible && _material == null) SetBackground(BackgroundId);
            _visible = visible;
        }

        private void EnsureSurface()
        {
            if (_surface != null) return;
            _mesh = new Mesh { name = "Immersive screen quad" };
            _mesh.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(.5f,-.5f,0), new Vector3(.5f,.5f,0), new Vector3(-.5f,.5f,0) };
            _mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            _mesh.triangles = new[] { 0,1,2,0,2,3 };
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            _surface = new GameObject("Katarune immersive background");
            _surface.transform.SetParent(transform, false);
            _surface.transform.localPosition = Vector3.forward;
            _surface.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _surface.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _surface.SetActive(false);
        }

        private void LateUpdate() => Advance(Time.unscaledDeltaTime);

        internal void Advance(float deltaTime)
        {
            if (_material == null) return;
            _opacity = Mathf.MoveTowards(_opacity, _visible ? 1f : 0f, Mathf.Max(0f, deltaTime) / .9f);
            _material.SetFloat("_Opacity", Mathf.SmoothStep(0f, 1f, _opacity));
            _motionTime += Mathf.Max(0f, deltaTime);
            _material.SetFloat("_MotionTime", _motionTime);
            _surface.SetActive(_opacity > 0f && _world == null);
            UpdateStage();
        }

        private void OnDestroy()
        {
            SetThirdPerson(false);
            Release(_world);
            Release(_surface);
            Release(_mesh);
            Release(_material);
        }

        private static void Release(UnityEngine.Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }
    }
}
