using System.Numerics;

namespace RetroMesh.Engine.Tests;

[TestClass]
public sealed class RenderShadowLightSelectionTests
{
    [TestMethod]
    public void Select_UsesAtMostTwoHighestPrioritySupportedLights()
    {
        RenderLight[] lights =
        [
            Light(RenderLightType.Directional, priority: 2),
            Light(RenderLightType.Spot, priority: 10),
            Light(RenderLightType.Directional, priority: 5)
        ];

        CollectionAssert.AreEqual(
            new[] { 1, 2 },
            RenderShadowLightSelection.Select(lights).ToArray());
    }

    [TestMethod]
    public void Select_IgnoresAmbientPointAndUnconfiguredLights()
    {
        RenderLight[] lights =
        [
            Light(RenderLightType.Ambient, priority: 100),
            Light(RenderLightType.Point, priority: 100),
            Light(RenderLightType.Spot),
            Light(RenderLightType.Directional, priority: 1)
        ];

        CollectionAssert.AreEqual(
            new[] { 3 },
            RenderShadowLightSelection.Select(lights).ToArray());
    }

    [TestMethod]
    public void Select_PreservesInputOrderWhenPrioritiesMatch()
    {
        RenderLight[] lights =
        [
            Light(RenderLightType.Spot, priority: 3),
            Light(RenderLightType.Directional, priority: 3),
            Light(RenderLightType.Spot, priority: 3)
        ];

        CollectionAssert.AreEqual(
            new[] { 0, 1 },
            RenderShadowLightSelection.Select(lights).ToArray());
    }

    private static RenderLight Light(RenderLightType type, int? priority = null)
    {
        var light = new RenderLight(
            type,
            Vector3.Zero,
            Vector3.UnitZ,
            Vector3.One,
            1f,
            100f,
            1f,
            0f);

        return priority.HasValue
            ? light with { Shadow = new RenderShadowSettings { Priority = priority.Value } }
            : light;
    }
}
