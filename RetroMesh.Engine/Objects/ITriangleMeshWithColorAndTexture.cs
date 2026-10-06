namespace RetroMesh.Engine
{
    public interface ITriangleMeshWithColorAndTexture : ITriangleMesh
    {
        string? Color { get; set; }
        string? TextureId { get; set; }
        TextureCoordinate Uv1 { get; set; }
        TextureCoordinate Uv2 { get; set; }
        TextureCoordinate Uv3 { get; set; }
        // Opt-in preserves the established RetroMesh/Omega Strain shading path.
        bool IsLit { get => false; set { } }
        TriangleMaterialMode MaterialMode { get => TriangleMaterialMode.Legacy; set { } }
        IVector3? LightingNormal { get => null; set { } }
    }
}
