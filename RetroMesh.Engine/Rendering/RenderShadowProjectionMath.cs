using System.Numerics;

namespace RetroMesh.Engine;

public static class RenderShadowProjectionMath
{
    public static Matrix4x4 CreateViewProjection(RenderLight light)
    {
        RenderShadowSettings settings = light.Shadow
            ?? throw new ArgumentException("The light has no shadow settings.", nameof(light));
        settings.Validate();
        if (light.Type is not (RenderLightType.Directional or RenderLightType.Spot))
            throw new ArgumentException("Only directional and spot lights support 0.4 shadow maps.", nameof(light));
        if (light.ViewDirection.LengthSquared() < 0.000001f)
            throw new ArgumentException("A shadow light requires a non-zero direction.", nameof(light));

        Vector3 direction = Vector3.Normalize(light.ViewDirection);
        Vector3 up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > 0.98f
            ? Vector3.UnitZ
            : Vector3.UnitY;

        if (light.Type == RenderLightType.Spot)
        {
            float outerCosine = Math.Clamp(light.OuterConeCosine, 0.001f, 0.9999f);
            float fieldOfView = Math.Clamp(
                2f * MathF.Acos(outerCosine),
                MathF.PI / 180f,
                MathF.PI * 0.99f);
            Matrix4x4 view = Matrix4x4.CreateLookAt(
                light.ViewPosition,
                light.ViewPosition + direction,
                up);
            Matrix4x4 projection = Matrix4x4.CreatePerspectiveFieldOfView(
                fieldOfView,
                1f,
                settings.NearPlane,
                settings.FarPlane);
            return view * projection;
        }

        Vector3 eye = light.ViewPosition - direction * (settings.FarPlane * 0.5f);
        Matrix4x4 directionalView = Matrix4x4.CreateLookAt(
            eye,
            light.ViewPosition,
            up);
        Matrix4x4 directionalProjection = Matrix4x4.CreateOrthographic(
            settings.OrthographicWidth,
            settings.OrthographicHeight,
            settings.NearPlane,
            settings.FarPlane);
        return directionalView * directionalProjection;
    }
}
