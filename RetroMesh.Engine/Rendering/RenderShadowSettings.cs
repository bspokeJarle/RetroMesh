namespace RetroMesh.Engine;

/// <summary>
/// Opt-in shadow-map settings for a directional or spot <see cref="RenderLight"/>.
/// Point-light cube shadows are intentionally outside the 0.4 shadow budget.
/// </summary>
public sealed record RenderShadowSettings
{
    public const int DefaultMapSize = 1024;
    public const int MinimumMapSize = 256;
    public const int MaximumMapSize = 4096;

    /// <summary>
    /// Higher-priority lights claim the fixed shadow slots first. Equal priorities
    /// retain the order supplied to the renderer.
    /// </summary>
    public int Priority { get; init; }

    public int MapSize { get; init; } = DefaultMapSize;

    public float DepthBias { get; init; } = 0.0015f;

    public float NormalBias { get; init; } = 0.02f;

    public float Strength { get; init; } = 0.72f;

    public float NearPlane { get; init; } = 1f;

    public float FarPlane { get; init; } = 4000f;

    /// <summary>
    /// Width of a directional light's orthographic shadow volume in view-space units.
    /// Spot lights derive their projection from the outer cone and ignore this value.
    /// </summary>
    public float OrthographicWidth { get; init; } = 2400f;

    /// <summary>
    /// Height of a directional light's orthographic shadow volume in view-space units.
    /// Spot lights derive their projection from the outer cone and ignore this value.
    /// </summary>
    public float OrthographicHeight { get; init; } = 1400f;

    public void Validate()
    {
        if (MapSize is < MinimumMapSize or > MaximumMapSize
            || (MapSize & (MapSize - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MapSize),
                $"Shadow map size must be a power of two between {MinimumMapSize} and {MaximumMapSize}.");
        }
        if (DepthBias < 0 || NormalBias < 0)
            throw new ArgumentOutOfRangeException(nameof(DepthBias), "Shadow biases cannot be negative.");
        if (Strength is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(Strength), "Shadow strength must be between 0 and 1.");
        if (NearPlane <= 0 || FarPlane <= NearPlane)
            throw new ArgumentOutOfRangeException(nameof(FarPlane), "Shadow far plane must exceed a positive near plane.");
        if (OrthographicWidth <= 0 || OrthographicHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(OrthographicWidth), "Directional shadow dimensions must be positive.");
    }
}
