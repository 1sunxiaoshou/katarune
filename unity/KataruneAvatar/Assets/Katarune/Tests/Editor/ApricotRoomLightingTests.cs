using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Katarune.Avatar.Tests
{
    public sealed class ApricotRoomLightingTests
    {
        private static GameObject Room => AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Katarune/ApricotRoom/ApricotRoom.prefab");

        [Test]
        public void WindowAndOverheadShareABoundedRealtimeShadowBudget()
        {
            int shadowLights = 0;
            var lights = Room.GetComponentsInChildren<Light>(true);
            Assert.That(lights.Length, Is.InRange(1, 4));
            foreach (var light in lights)
            {
                Assert.That(light.type, Is.Not.EqualTo(LightType.Directional), light.name);
                Assert.That(light.lightmapBakeType, Is.EqualTo(LightmapBakeType.Realtime), light.name);
                if (light.shadows == LightShadows.None) continue;
                Assert.That(light.type, Is.EqualTo(LightType.Spot), light.name);
                ++shadowLights;
            }
            Assert.That(shadowLights, Is.InRange(1, 2));
            foreach (var renderer in Room.GetComponentsInChildren<MeshRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (!renderer.enabled || !material.HasProperty("_LineWeight")) continue;
                Assert.That(renderer.receiveShadows, Is.True, renderer.name);
                Assert.That(renderer.shadowCastingMode, Is.Not.EqualTo(ShadowCastingMode.Off), renderer.name);
                Assert.That(material.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0), renderer.name);
                Assert.That(material.FindPass("Keyline"), Is.GreaterThanOrEqualTo(0), renderer.name);
                Assert.That(material.HasProperty("_ShadowColor"), Is.True, renderer.name);
            }
        }

        [Test]
        public void SwitchingAndDimmingEachFixtureUpdatesOnlyItsOwnEmission()
        {
            var instance = Object.Instantiate(Room);
            try
            {
                var fixtures = instance.GetComponentsInChildren<ApricotLamp>(true);
                Assert.That(fixtures.Length, Is.EqualTo(3));
                var block = new MaterialPropertyBlock();
                foreach (var fixture in fixtures)
                {
                    var renderer = fixture.GetComponent<MeshRenderer>();
                    var light = fixture.GetComponentInChildren<Light>();
                    var material = renderer.sharedMaterial;
                    Assert.That(light, Is.Not.Null, renderer.name);
                    float Output()
                    {
                        fixture.Refresh();
                        renderer.GetPropertyBlock(block);
                        return block.GetVector("_RoomLamp").x;
                    }
                    var full = Output();
                    Assert.That(full, Is.GreaterThan(0f), light.name);
                    light.intensity *= .5f;
                    Assert.That(Output(), Is.EqualTo(full * .5f).Within(.001f), light.name);
                    light.enabled = false;
                    Assert.That(Output(), Is.Zero, light.name);
                    Assert.That(renderer.sharedMaterial, Is.SameAs(material), renderer.name);
                    Assert.That(material.GetVector("_RoomLamp"), Is.EqualTo(Vector4.zero));
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
