using UnityEngine;

namespace Katarune.Avatar
{
    // The material only contains a mask. Switching or dimming a fixture
    // therefore changes both the actual light and its visible emissive paint.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class ApricotLamp : MonoBehaviour
    {
        private static readonly int Lamp = Shader.PropertyToID("_RoomLamp");
        [SerializeField] private Light source;
        [SerializeField, Min(.0001f)] private float nominalIntensity = 1f;

        private MeshRenderer _fixture;
        private MaterialPropertyBlock _values;
        private Color _last;

        private void OnEnable()
        {
            _fixture = GetComponent<MeshRenderer>();
            _values ??= new MaterialPropertyBlock();
            _last = Color.clear;
            Refresh();
        }

        private void LateUpdate() => Refresh();

        internal void Refresh()
        {
            if (!_fixture) return;
            var emission = source && source.isActiveAndEnabled
                ? source.color.linear * (source.intensity / Mathf.Max(nominalIntensity, .0001f))
                : Color.clear;
            if (_last == emission) return;
            _last = emission;
            _fixture.GetPropertyBlock(_values);
            _values.SetVector(Lamp, (Vector4)emission);
            _fixture.SetPropertyBlock(_values);
        }

        private void OnDisable()
        {
            if (!_fixture) return;
            _fixture.GetPropertyBlock(_values);
            _values.SetVector(Lamp, Vector4.zero);
            _fixture.SetPropertyBlock(_values);
        }
    }
}
