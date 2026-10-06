using System.Numerics;

namespace RetroMesh.Engine.Tests;

[TestClass]
public sealed class RenderLightMathTests
{
    [TestMethod]
    public void AmbientLightDoesNotDependOnSurfaceNormal()
    {
        RenderLight light = Light(RenderLightType.Ambient, intensity: 0.25f);

        Vector3 result = RenderLightMath.Calculate(
            light, Vector3.Zero, -Vector3.UnitZ);

        Assert.AreEqual(new Vector3(0.25f), result);
    }

    [TestMethod]
    public void PointLightUsesSquaredRangeAttenuationAndDiffuseNormal()
    {
        RenderLight light = Light(
            RenderLightType.Point,
            position: new Vector3(0, 0, 5),
            range: 10);

        Vector3 facing = RenderLightMath.Calculate(
            light, Vector3.Zero, Vector3.UnitZ);
        Vector3 facingAway = RenderLightMath.Calculate(
            light, Vector3.Zero, -Vector3.UnitZ);

        Assert.AreEqual(new Vector3(0.25f), facing);
        Assert.AreEqual(Vector3.Zero, facingAway);
    }

    [TestMethod]
    public void SpotlightRejectsSurfaceOutsideOuterCone()
    {
        RenderLight light = Light(
            RenderLightType.Spot,
            position: Vector3.Zero,
            direction: Vector3.UnitZ,
            range: 20,
            innerConeCosine: MathF.Cos(MathF.PI / 6),
            outerConeCosine: MathF.Cos(MathF.PI / 4));

        Vector3 inside = RenderLightMath.Calculate(
            light, new Vector3(0, 0, 5), -Vector3.UnitZ);
        Vector3 outside = RenderLightMath.Calculate(
            light, new Vector3(5, 0, 0), -Vector3.UnitX);

        Assert.IsTrue(inside.X > 0);
        Assert.AreEqual(Vector3.Zero, outside);
    }

    [TestMethod]
    public void LightBudgetUsesOnlyFirstEightSources()
    {
        RenderLight[] lights = Enumerable.Range(0, 12)
            .Select(_ => Light(RenderLightType.Ambient, intensity: 0.1f))
            .ToArray();

        Vector3 result = RenderLightMath.Calculate(
            lights, Vector3.Zero, Vector3.UnitZ);

        Assert.AreEqual(0.8f, result.X, 0.0001f);
    }

    private static RenderLight Light(
        RenderLightType type,
        Vector3 position = default,
        Vector3 direction = default,
        float intensity = 1,
        float range = 1,
        float innerConeCosine = 1,
        float outerConeCosine = 0)
        => new(
            type,
            position,
            direction,
            Vector3.One,
            intensity,
            range,
            innerConeCosine,
            outerConeCosine);
}
