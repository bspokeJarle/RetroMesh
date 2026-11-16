namespace RetroMesh.Engine
{
    /// <summary>
    /// Controls whether viewport rejection is evaluated per triangle or atomically
    /// for the complete renderable object. Back-face culling remains per triangle.
    /// </summary>
    public enum ProjectionViewportCullingMode
    {
        TriangleCentroid = 0,
        WholeObject = 1,
        /// <summary>
        /// The caller already selected complete objects for the render list.
        /// Projection still performs winding-based back-face rejection and
        /// skips vertices that cannot be projected, but applies no additional
        /// viewport or distance decision to individual triangles or parts.
        /// </summary>
        None = 2
    }
}
