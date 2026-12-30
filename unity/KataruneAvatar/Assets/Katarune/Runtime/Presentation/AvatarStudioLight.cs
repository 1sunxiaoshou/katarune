using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarStudioLight
    {
        private Light _studioSun;
        private float _previousIntensity;
        private Quaternion _previousRotation;
        private Color _previousColor;

        internal bool Active => _studioSun;

        // SceneUISetup/ModelLight, in the same world axes as the imported avatar.
        // LightDirection is a separate transform on the camera, without a Light.
        internal void SetEnabled(bool enabled)
        {
            if (enabled && _studioSun && _studioSun == RenderSettings.sun) return;
            if (_studioSun)
            {
                _studioSun.intensity = _previousIntensity;
                _studioSun.transform.rotation = _previousRotation;
                _studioSun.color = _previousColor;
                _studioSun = null;
            }
            if (!enabled || !RenderSettings.sun) return;
            _studioSun = RenderSettings.sun;
            _previousIntensity = _studioSun.intensity;
            _previousRotation = _studioSun.transform.rotation;
            _previousColor = _studioSun.color;
            _studioSun.intensity = 1f;
            _studioSun.transform.rotation = new Quaternion(0, -0.9636305f, 0, 0.26723844f);
            _studioSun.color = new Color32(226, 222, 200, 255);
        }
    }
}
