using System.Numerics;

namespace RetroMesh.Engine.Tests;

[TestClass]
public sealed class RenderShadowProjectionMathTests
{
    [TestMethod]
    public void SpotProjection_PlacesPointAlongDirectionInsideClipVolume()
    {
        RenderLight light = Light(RenderLightType.Spot) with
        {
            Shadow = new RenderShadowSettings { NearPlane = 1, FarPlane = 100 }
        };

        Matrix4x4 matrix = RenderShadowProjectionMath.CreateViewProjection(light);
        Vector4 clip = Vector4.Transform(new Vector4(0, 0, -10, 1), matrix);

        Assert.IsTrue(clip.W > 0);
        Assert.IsTrue(MathF.Abs(clip.X / clip.W) < 0.001f);
        Assert.IsTrue(MathF.Abs(clip.Y / clip.W) < 0.001f);
        Assert.IsTrue(clip.Z / clip.W is >= 0 and <= 1);
    }

    [TestMethod]
    public void DirectionalProjection_CentersConfiguredFocusPosition()
    {
        RenderLight light = Light(RenderLightType.Directional) with
        {
            ViewPosition = new Vector3(40, 20, -30),
            Shadow = new RenderShadowSettings
            {
                NearPlane = 1,
                FarPlane = 200,
                OrthographicWidth = 100,
                OrthographicHeight = 100
            }
        };

        Matrix4x4 matrix = RenderShadowProjectionMath.CreateViewProjection(light);
        Vector4 clip = Vector4.Transform(new Vector4(light.ViewPosition, 1), matrix);

        Assert.IsTrue(MathF.Abs(clip.X / clip.W) < 0.001f);
        Assert.IsTrue(MathF.Abs(clip.Y / clip.W) < 0.001f);
        Assert.IsTrue(clip.Z / clip.W is >= 0 and <= 1);
    }

    [TestMethod]
    public void Settings_RejectNonPowerOfTwoMapSize()
    {
        var settings = new RenderShadowSettings { MapSize = 1000 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(settings.Validate);
    }

    private static RenderLight Light(RenderLightType type)
        => new(
            type,
            Vector3.Zero,
            -Vector3.UnitZ,
            Vector3.One,
            1,
            100,
            0.95f,
            0.8f);
}
