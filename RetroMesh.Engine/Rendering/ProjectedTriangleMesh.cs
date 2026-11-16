using System.Numerics;

namespace RetroMesh.Engine
{
    public struct ProjectedTriangleMesh : IProjectedTriangle, IComparable<ProjectedTriangleMesh>
    {
        public string PartName { get; set; }
        public bool UseEffectRenderingPipeline { get; set; }
        public float CalculatedZ { get; set; }
        public float Normal { get; set; }
        public float TriangleAngle { get; set; }
        public int X1 { get; set; }
        public int Y1 { get; set; }
        public int X2 { get; set; }
        public int Y2 { get; set; }
        public int X3 { get; set; }
        public int Y3 { get; set; }
        public string Color { get; set; }
        /// <summary>
        /// Optional per-triangle opacity. Zero preserves the legacy opaque default;
        /// positive values are clamped to the 0..1 alpha range by renderers.
        /// </summary>
        public float Opacity { get; set; }
        public string? TextureId { get; set; }
        public TextureCoordinate Uv1 { get; set; }
        public TextureCoordinate Uv2 { get; set; }
        public TextureCoordinate Uv3 { get; set; }
        public float Rhw1 { get; set; }
        public float Rhw2 { get; set; }
        public float Rhw3 { get; set; }
        public bool IsLit { get; set; }
        public TriangleMaterialMode MaterialMode { get; set; }
        public Vector3 ViewPosition1 { get; set; }
        public Vector3 ViewPosition2 { get; set; }
        public Vector3 ViewPosition3 { get; set; }
        public Vector3 ViewNormal1 { get; set; }
        public Vector3 ViewNormal2 { get; set; }
        public Vector3 ViewNormal3 { get; set; }
        public string? DepthFadeColor { get; set; }
        public float DepthFadeAmount { get; set; }

        public readonly int CompareTo(ProjectedTriangleMesh other)
            => CalculatedZ.CompareTo(other.CalculatedZ);
    }
}
