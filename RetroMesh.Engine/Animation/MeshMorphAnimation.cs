using System;

namespace RetroMesh.Engine
{
    public static class MeshMorphAnimation
    {
        public static void Apply(
            I3dObjectPart part,
            MeshMorphTarget from,
            MeshMorphTarget to,
            float amount)
        {
            ArgumentNullException.ThrowIfNull(part);
            ArgumentNullException.ThrowIfNull(from);
            ArgumentNullException.ThrowIfNull(to);

            if (part.Triangles.Count != from.TriangleCount || part.Triangles.Count != to.TriangleCount)
                throw new ArgumentException("Morph targets must have the same triangle topology as the destination part.");

            amount = Math.Clamp(amount, 0f, 1f);
            for (int triangleIndex = 0; triangleIndex < part.Triangles.Count; triangleIndex++)
            {
                var triangle = part.Triangles[triangleIndex];
                int offset = triangleIndex * 3;
                ApplyVertex(triangle.vert1, from.GetPosition(offset), to.GetPosition(offset), amount);
                ApplyVertex(triangle.vert2, from.GetPosition(offset + 1), to.GetPosition(offset + 1), amount);
                ApplyVertex(triangle.vert3, from.GetPosition(offset + 2), to.GetPosition(offset + 2), amount);
            }
        }

        private static void ApplyVertex(IVector3 destination, IVector3 from, IVector3 to, float amount)
        {
            destination.x = Lerp(from.x, to.x, amount);
            destination.y = Lerp(from.y, to.y, amount);
            destination.z = Lerp(from.z, to.z, amount);
        }

        private static float Lerp(float from, float to, float amount)
            => from + ((to - from) * amount);
    }
}
