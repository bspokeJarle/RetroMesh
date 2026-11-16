using System;
using System.Collections.Generic;

namespace RetroMesh.Engine
{
    public sealed class ObjectFrameTransformer
    {
        private static readonly float InverseLightLength = 1f / MathF.Sqrt(
            37.5f * 37.5f + 137.5f * 137.5f + 250f * 250f);
        private readonly MeshRotation meshRotation;

        public ObjectFrameTransformer()
            : this(new MeshRotation())
        {
        }

        public ObjectFrameTransformer(MeshRotation meshRotation)
        {
            this.meshRotation = meshRotation ?? throw new ArgumentNullException(nameof(meshRotation));
        }

        public void RotateObjectGeometry(IRenderable3dObject renderableObject)
        {
            if (renderableObject.Rotation == null)
                return;

            if (renderableObject.CrashBoxesFollowRotation)
                renderableObject.CrashBoxes = RotateCrashBoxes(renderableObject.CrashBoxes, renderableObject.Rotation);

            foreach (var part in renderableObject.ObjectParts)
            {
                part.Triangles = RotateMesh(part.Triangles, renderableObject.Rotation);
            }
        }

        public List<List<IVector3>> RotateCrashBoxes(
            IReadOnlyList<List<IVector3>>? crashBoxes,
            IVector3 rotation)
        {
            if (crashBoxes == null || crashBoxes.Count == 0)
                return new List<List<IVector3>>();

            var rotatedCrashboxes = new List<List<IVector3>>(crashBoxes.Count);

            for (int boxIndex = 0; boxIndex < crashBoxes.Count; boxIndex++)
            {
                var crashBox = crashBoxes[boxIndex];
                var rotated = new List<IVector3>(crashBox.Count);

                for (int pointIndex = 0; pointIndex < crashBox.Count; pointIndex++)
                {
                    rotated.Add(RotatePoint(crashBox[pointIndex], rotation));
                }

                rotatedCrashboxes.Add(rotated);
            }

            return rotatedCrashboxes;
        }

        public IVector3 RotatePoint(IVector3 point, IVector3 rotation)
        {
            var rotatedPoint = meshRotation.RotatePoint(rotation.z, point, 'Z');
            rotatedPoint = meshRotation.RotatePoint(rotation.y, rotatedPoint, 'Y');
            return meshRotation.RotatePoint(rotation.x, rotatedPoint, 'X');
        }

        public List<ITriangleMeshWithColorAndTexture> RotateMesh(
            List<ITriangleMeshWithColorAndTexture> mesh,
            IVector3 rotation)
        {
            return RotateMesh(mesh, rotation.x, rotation.y, rotation.z);
        }

        public List<ITriangleMeshWithColorAndTexture> RotateMesh(
            List<ITriangleMeshWithColorAndTexture> mesh,
            float rotationX,
            float rotationY,
            float rotationZ)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            if (mesh.Count == 0)
                return mesh;
            if (rotationX == 0f && rotationY == 0f && rotationZ == 0f)
            {
                for (int i = 0; i < mesh.Count; i++)
                    CalculateNormalAndAngle(mesh[i]);
                return mesh;
            }

            Span<float> sinCos = stackalloc float[6];
            CalculateSinCos(rotationX, sinCos, 0);
            CalculateSinCos(rotationY, sinCos, 2);
            CalculateSinCos(rotationZ, sinCos, 4);
            float sinX = sinCos[0], cosX = sinCos[1];
            float sinY = sinCos[2], cosY = sinCos[3];
            float sinZ = sinCos[4], cosZ = sinCos[5];

            for (int i = 0; i < mesh.Count; i++)
                RotateTriangle(mesh[i], sinX, cosX, sinY, cosY, sinZ, cosZ);
            return mesh;
        }

        public List<ITriangleMeshWithColorAndTexture> RotateMesh(
            List<ITriangleMeshWithColorAndTexture> mesh,
            float firstX,
            float firstY,
            float firstZ,
            float secondX,
            float secondY,
            float secondZ)
        {
            return RotateMesh(mesh, firstX, firstY, firstZ, secondX, secondY, secondZ, 0f, 0f, 0f);
        }

        public List<ITriangleMeshWithColorAndTexture> RotateMesh(
            List<ITriangleMeshWithColorAndTexture> mesh,
            float firstX,
            float firstY,
            float firstZ,
            float secondX,
            float secondY,
            float secondZ,
            float translationX,
            float translationY,
            float translationZ)
        {
            ArgumentNullException.ThrowIfNull(mesh);
            if (mesh.Count == 0)
                return mesh;

            bool hasRotation = firstX != 0f || firstY != 0f || firstZ != 0f
                || secondX != 0f || secondY != 0f || secondZ != 0f;

            Span<float> sinCos = stackalloc float[12];
            if (hasRotation)
            {
                CalculateSinCos(firstX, sinCos, 0);
                CalculateSinCos(firstY, sinCos, 2);
                CalculateSinCos(firstZ, sinCos, 4);
                CalculateSinCos(secondX, sinCos, 6);
                CalculateSinCos(secondY, sinCos, 8);
                CalculateSinCos(secondZ, sinCos, 10);
            }

            for (int i = 0; i < mesh.Count; i++)
            {
                ITriangleMeshWithColorAndTexture triangle = mesh[i];
                if (hasRotation)
                {
                    RotatePointTwice(triangle.vert1, sinCos);
                    RotatePointTwice(triangle.vert2, sinCos);
                    RotatePointTwice(triangle.vert3, sinCos);
                    if (triangle.LightingNormal is { } lightingNormal)
                        RotatePointTwice(lightingNormal, sinCos);
                }
                CalculateNormalAndAngle(triangle);
                if (translationX != 0f || translationY != 0f || translationZ != 0f)
                {
                    TranslatePoint(triangle.vert1, translationX, translationY, translationZ);
                    TranslatePoint(triangle.vert2, translationX, translationY, translationZ);
                    TranslatePoint(triangle.vert3, translationX, translationY, translationZ);
                }
            }
            return mesh;
        }

        private static void TranslatePoint(IVector3 point, float x, float y, float z)
        {
            point.x += x;
            point.y += y;
            point.z += z;
        }

        private static void CalculateSinCos(float angle, Span<float> sinCos, int offset)
        {
            double radians = Math.PI * angle / 180.0;
            sinCos[offset] = (float)Math.Sin(radians);
            sinCos[offset + 1] = (float)Math.Cos(radians);
        }

        private static void RotateTriangle(
            ITriangleMeshWithColorAndTexture triangle,
            float sinX, float cosX,
            float sinY, float cosY,
            float sinZ, float cosZ)
        {
            RotatePoint(triangle.vert1, sinX, cosX, sinY, cosY, sinZ, cosZ);
            RotatePoint(triangle.vert2, sinX, cosX, sinY, cosY, sinZ, cosZ);
            RotatePoint(triangle.vert3, sinX, cosX, sinY, cosY, sinZ, cosZ);
            if (triangle.LightingNormal is { } lightingNormal)
                RotatePoint(lightingNormal, sinX, cosX, sinY, cosY, sinZ, cosZ);
            CalculateNormalAndAngle(triangle);
        }

        private static void RotatePoint(
            IVector3 point,
            float sinX, float cosX,
            float sinY, float cosY,
            float sinZ, float cosZ)
        {
            float x = point.x, y = point.y, z = point.z;
            float nextX = x * cosZ - y * sinZ;
            float nextY = y * cosZ + x * sinZ;
            x = nextX; y = nextY;
            nextX = x * cosY + z * sinY;
            float nextZ = z * cosY - x * sinY;
            x = nextX; z = nextZ;
            point.x = x;
            point.y = y * cosX - z * sinX;
            point.z = z * cosX + y * sinX;
        }

        private static void RotatePointTwice(IVector3 point, ReadOnlySpan<float> sinCos)
        {
            float x = point.x, y = point.y, z = point.z;
            float nextX = x * sinCos[5] - y * sinCos[4];
            float nextY = y * sinCos[5] + x * sinCos[4];
            x = nextX; y = nextY;
            nextX = x * sinCos[3] + z * sinCos[2];
            float nextZ = z * sinCos[3] - x * sinCos[2];
            x = nextX; z = nextZ;
            float firstY = y * sinCos[1] - z * sinCos[0];
            float firstZ = z * sinCos[1] + y * sinCos[0];

            nextX = x * sinCos[11] - firstY * sinCos[10];
            nextY = firstY * sinCos[11] + x * sinCos[10];
            x = nextX; y = nextY; z = firstZ;
            nextX = x * sinCos[9] + z * sinCos[8];
            nextZ = z * sinCos[9] - x * sinCos[8];
            x = nextX; z = nextZ;
            point.x = x;
            point.y = y * sinCos[7] - z * sinCos[6];
            point.z = z * sinCos[7] + y * sinCos[6];
        }

        private static void CalculateNormalAndAngle(ITriangleMeshWithColorAndTexture triangle)
        {
            IVector3 v1 = triangle.vert1;
            IVector3 v2 = triangle.vert2;
            IVector3 v3 = triangle.vert3;
            float ux = v2.x - v1.x, uy = v2.y - v1.y, uz = v2.z - v1.z;
            float vx = v3.x - v1.x, vy = v3.y - v1.y, vz = v3.z - v1.z;
            float nx = uy * vz - uz * vy;
            float ny = uz * vx - ux * vz;
            float nz = ux * vy - uy * vx;
            float length = MathF.Max(1e-6f, MathF.Sqrt(nx * nx + ny * ny + nz * nz));

            // Back-face culling is a geometric decision. Keep the face normal
            // derived from transformed winding even when the asset supplies a
            // separate smooth/authored normal for lighting.
            nx /= length;
            ny /= length;
            nz /= length;
            triangle.normal1.x = nx;
            triangle.normal1.y = ny;
            triangle.normal1.z = nz;

            float shadingX = nx;
            float shadingY = ny;
            float shadingZ = nz;

            if (triangle.LightingNormal is { } authoredNormal)
            {
                float authoredLength = MathF.Max(1e-6f, MathF.Sqrt(
                    authoredNormal.x * authoredNormal.x
                    + authoredNormal.y * authoredNormal.y
                    + authoredNormal.z * authoredNormal.z));
                shadingX = authoredNormal.x / authoredLength;
                shadingY = authoredNormal.y / authoredLength;
                shadingZ = authoredNormal.z / authoredLength;
            }

            triangle.angle = (37.5f * shadingX + 137.5f * shadingY + 250f * shadingZ)
                * InverseLightLength;
        }
    }
}
