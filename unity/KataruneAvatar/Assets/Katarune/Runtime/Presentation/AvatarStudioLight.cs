using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarStudioLight
    {
        private Light _studioSun;
        private float _previousIntensity;
        private Quaternion _previousRotation;
        private Color _previousAmbient;

        // The neutral studio used to compare the original character materials.
        // Leave an installed world's own lighting and other avatar types alone.
        internal void SetEnabled(bool enabled)
        {
            if (enabled && _studioSun) return;
            if (_studioSun)
            {
                _studioSun.intensity = _previousIntensity;
                _studioSun.transform.rotation = _previousRotation;
                RenderSettings.ambientLight = _previousAmbient;
                _studioSun = null;
            }
            if (!enabled || !RenderSettings.sun) return;
            _studioSun = RenderSettings.sun;
            _previousIntensity = _studioSun.intensity;
            _previousRotation = _studioSun.transform.rotation;
            _previousAmbient = RenderSettings.ambientLight;
            _studioSun.intensity = .78f;
            _studioSun.transform.rotation = Quaternion.Euler(37f, 202f, 0f);
            RenderSettings.ambientLight = Color.white * .48f;
        }
    }
}
