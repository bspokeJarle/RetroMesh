using System;

namespace RetroMesh.Engine
{
    public sealed class MeshMorphTarget
    {
        private readonly EngineVector3[] positions;

        private MeshMorphTarget(EngineVector3[] positions)
        {
            this.positions = positions;
        }

        public int TriangleCount => positions.Length / 3;

        public static MeshMorphTarget Capture(I3dObjectPart part)
        {
            ArgumentNullException.ThrowIfNull(part);
            var positions = new EngineVector3[checked(part.Triangles.Count * 3)];

            for (int triangleIndex = 0; triangleIndex < part.Triangles.Count; triangleIndex++)
            {
                var triangle = part.Triangles[triangleIndex];
                int offset = triangleIndex * 3;
                positions[offset] = Copy(triangle.vert1);
                positions[offset + 1] = Copy(triangle.vert2);
                positions[offset + 2] = Copy(triangle.vert3);
            }

            return new MeshMorphTarget(positions);
        }

        internal EngineVector3 GetPosition(int index) => positions[index];

        private static EngineVector3 Copy(IVector3 source)
            => new(source.x, source.y, source.z);
    }
}
