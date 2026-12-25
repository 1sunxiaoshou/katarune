using System;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarDesktopProjection
    {
        private const float MinimumVisibleDesktopPixels = 64f;
        internal Vector2 Center { get; private set; } = new(.78f, .5f);
        internal float Height { get; private set; } = .65f;

        internal bool Place(float x, float y, float height)
        {
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(height)) return false;
            Center = new Vector2(x, y);
            Height = Mathf.Max(.05f, height);
            return true;
        }

        internal void Project(Camera camera, Bounds bounds, float baseFieldOfView)
        {
            var baseBounds = GetViewportBounds(camera, bounds);
            // Stop only at the camera's valid 1-degree FOV, not at a full-body
            // or screen-width fit. This also keeps a reverse scroll responsive.
            var minimumFovMagnification = Mathf.Tan(baseFieldOfView * .5f * Mathf.Deg2Rad)
                / Mathf.Tan(.5f * Mathf.Deg2Rad);
            Height = Mathf.Min(Height,
                Mathf.Max(0.05f, baseBounds.height * minimumFovMagnification));
            var magnification = Height / Mathf.Max(0.01f, baseBounds.height);
            camera.fieldOfView = Mathf.Max(1f,
                GetFieldOfViewForMagnification(baseFieldOfView, magnification));
            var projected = GetViewportBounds(camera, bounds);
            Center = ClampDesktopCenter(Center, projected,
                new Vector2(Screen.width, Screen.height));
            camera.lensShift = -(new Vector2(Center.x - projected.center.x,
                Center.y - projected.center.y));
        }

        internal static Vector2 ClampDesktopCenter(Vector2 center, Rect projected, Vector2 screenSize)
        {
            // Leave enough of the projected model on screen to start another drag.
            // A smaller model stays fully visible instead of being reduced to a sliver.
            var visibleX = Mathf.Min(projected.width,
                MinimumVisibleDesktopPixels / Mathf.Max(1f, screenSize.x));
            var visibleY = Mathf.Min(projected.height,
                MinimumVisibleDesktopPixels / Mathf.Max(1f, screenSize.y));
            return new Vector2(
                Mathf.Clamp(center.x,
                    visibleX - (projected.xMax - projected.center.x),
                    1f - visibleX - (projected.xMin - projected.center.x)),
                Mathf.Clamp(center.y,
                    visibleY - (projected.yMax - projected.center.y),
                    1f - visibleY - (projected.yMin - projected.center.y)));
        }

        internal static float GetFieldOfViewForMagnification(float baseFieldOfViewDegrees, float magnification)
        {
            var baseHalfAngle = Mathf.Clamp(baseFieldOfViewDegrees, 1f, 179f) * 0.5f * Mathf.Deg2Rad;
            var safeMagnification = Mathf.Max(0.0001f, magnification);
            return Mathf.Atan(Mathf.Tan(baseHalfAngle) / safeMagnification) * 2f * Mathf.Rad2Deg;
        }

        internal static Rect GetViewportBounds(Camera camera, Bounds bounds)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (var x = -1; x <= 1; x += 2)
            for (var y = -1; y <= 1; y += 2)
            for (var z = -1; z <= 1; z += 2)
            {
                var world = bounds.center + Vector3.Scale(
                    bounds.extents,
                    new Vector3(x, y, z));
                var viewport = camera.WorldToViewportPoint(world);
                minimum = Vector2.Min(minimum, viewport);
                maximum = Vector2.Max(maximum, viewport);
            }
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }
    }
}
