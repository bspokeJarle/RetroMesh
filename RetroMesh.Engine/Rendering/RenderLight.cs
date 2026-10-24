using System.Numerics;

namespace RetroMesh.Engine
{
    public enum RenderLightType
    {
        Ambient,
        Directional,
        Point,
        Spot
    }

    public readonly record struct RenderLight(
        RenderLightType Type,
        Vector3 ViewPosition,
        Vector3 ViewDirection,
        Vector3 Color,
        float Intensity,
        float Range,
        float InnerConeCosine,
        float OuterConeCosine)
    {
        /// <summary>
        /// Optional shadow-map configuration. A null value preserves the pre-0.4
        /// lighting path and does not allocate or render a shadow map.
        /// </summary>
        public RenderShadowSettings? Shadow { get; init; }
    }
}
