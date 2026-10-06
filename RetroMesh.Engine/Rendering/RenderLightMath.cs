using System.Numerics;

namespace RetroMesh.Engine;

/// <summary>
/// CPU reference for the diffuse light contract implemented by the Direct3D
/// pixel shader. It keeps attenuation and cone semantics independently
/// testable without requiring a graphics device in the engine test suite.
/// </summary>
public static class RenderLightMath
{
    public static Vector3 Calculate(
        IReadOnlyList<RenderLight> lights,
        Vector3 viewPosition,
        Vector3 viewNormal,
        int maximumLights = 8)
    {
        Vector3 normal = NormalizeOr(viewNormal, Vector3.UnitZ);
        Vector3 result = Vector3.Zero;
        for (int index = 0; index < Math.Min(maximumLights, lights.Count); index++)
            result += Calculate(lights[index], viewPosition, normal);
        return Vector3.Max(result, Vector3.Zero);
    }

    public static Vector3 Calculate(
        RenderLight light,
        Vector3 viewPosition,
        Vector3 viewNormal)
    {
        float intensity = Math.Max(0, light.Intensity);
        if (light.Type == RenderLightType.Ambient)
            return light.Color * intensity;

        Vector3 normal = NormalizeOr(viewNormal, Vector3.UnitZ);
        Vector3 toLight;
        float attenuation = 1;
        if (light.Type == RenderLightType.Directional)
        {
            toLight = NormalizeOr(-light.ViewDirection, normal);
        }
        else
        {
            Vector3 delta = light.ViewPosition - viewPosition;
            float distance = delta.Length();
            toLight = distance > 0.0001f ? delta / distance : normal;
            float range = Math.Max(light.Range, 0.0001f);
            float rangeFactor = Math.Clamp(1 - distance / range, 0, 1);
            attenuation = rangeFactor * rangeFactor;

            if (light.Type == RenderLightType.Spot)
            {
                Vector3 direction = NormalizeOr(light.ViewDirection, Vector3.UnitZ);
                float cone = Vector3.Dot(direction, -toLight);
                attenuation *= SmoothStep(
                    light.OuterConeCosine,
                    light.InnerConeCosine,
                    cone);
            }
        }

        float diffuse = Math.Clamp(Vector3.Dot(normal, toLight), 0, 1);
        return light.Color * intensity * attenuation * diffuse;
    }

    private static Vector3 NormalizeOr(Vector3 value, Vector3 fallback)
        => value.LengthSquared() > 0.00000001f
            ? Vector3.Normalize(value)
            : fallback;

    private static float SmoothStep(float minimum, float maximum, float value)
    {
        float width = maximum - minimum;
        if (Math.Abs(width) < 0.000001f)
            return value >= maximum ? 1 : 0;
        float amount = Math.Clamp((value - minimum) / width, 0, 1);
        return amount * amount * (3 - 2 * amount);
    }
}
