#ifndef KATARUNE_PARTICLE_VIEW_INCLUDED
#define KATARUNE_PARTICLE_VIEW_INCLUDED

// These inputs are provided by the camera, never stored in the source material.
// A full-resolution view without an exposure history leaves both scales at zero.
float _HalfResParticleSamplingMipBias;
float _AutoExposureScale;
TEXTURE2D(_PrevExposureTex);

float ParticleExposure()
{
    if (_AutoExposureScale <= 0) return 1;
    float previous = LOAD_TEXTURE2D(_PrevExposureTex, uint2(0, 0)).g;
    return lerp(1, previous, _AutoExposureScale);
}

#endif
