namespace RetroMesh.Engine;

/// <summary>
/// Selects the deterministic subset of scene lights that receive shadow maps.
/// Regular lighting remains subject to the renderer's separate light budget.
/// </summary>
public static class RenderShadowLightSelection
{
    public const int MaximumShadowCastingLights = 2;

    public static IReadOnlyList<int> Select(IReadOnlyList<RenderLight> lights)
    {
        ArgumentNullException.ThrowIfNull(lights);

        return lights
            .Select(static (light, index) => new Candidate(index, light))
            .Where(static candidate =>
                candidate.Light.Shadow is not null &&
                candidate.Light.Type is RenderLightType.Directional or RenderLightType.Spot)
            .OrderByDescending(static candidate => candidate.Light.Shadow!.Priority)
            .ThenBy(static candidate => candidate.Index)
            .Take(MaximumShadowCastingLights)
            .Select(static candidate => candidate.Index)
            .ToArray();
    }

    private readonly record struct Candidate(int Index, RenderLight Light);
}
