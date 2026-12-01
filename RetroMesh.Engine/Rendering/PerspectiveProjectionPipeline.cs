using System;
using System.Collections.Generic;
using System.Numerics;

namespace RetroMesh.Engine
{
    public sealed class PerspectiveProjectionPipeline<TTriangle>
        where TTriangle : IProjectedTriangle
    {
        private const double DebugCrashBoxScreenMargin = 0.05;
        private static readonly (int, int, int)[] CrashBoxFaceTriangles =
        {
            (0, 1, 2), (0, 2, 3),
            (4, 6, 5), (4, 7, 6),
            (4, 5, 1), (4, 1, 0),
            (3, 2, 6), (3, 6, 7),
            (0, 3, 7), (0, 7, 4),
            (1, 5, 6), (1, 6, 2)
        };

        private readonly IProjectionViewport viewport;
        private readonly Func<TTriangle> triangleFactory;

        public PerspectiveProjectionPipeline(
            IProjectionViewport viewport,
            Func<TTriangle> triangleFactory)
        {
            this.viewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
            this.triangleFactory = triangleFactory ?? throw new ArgumentNullException(nameof(triangleFactory));
        }

        public int EstimateTriangleCapacity(
            IReadOnlyList<IRenderable3dObject> objects,
            Func<IRenderable3dObject, bool>? includeObject = null,
            Func<IRenderable3dObject, bool>? includeCrashBoxDebug = null)
        {
            int expectedCapacity = 0;
            int includedObjectCount = 0;
            for (int objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var obj = objects[objectIndex];
                if (obj == null)
                    continue;

                if (includeObject != null && !includeObject(obj))
                    continue;

                includedObjectCount++;

                var parts = obj.ObjectParts;
                for (int partIndex = 0; partIndex < parts.Count; partIndex++)
                {
                    var part = parts[partIndex];
                    if (!part.IsVisible)
                        continue;

                    expectedCapacity += part.Triangles.Count;
                }

                if (includeCrashBoxDebug?.Invoke(obj) == true && obj.CrashBoxes != null)
                    expectedCapacity += obj.CrashBoxes.Count * 12;
            }

            return Math.Max(expectedCapacity, includedObjectCount * 2);
        }

        public void ConvertObjectTo2d(
            IRenderable3dObject obj,
            double objPosX,
            double objPosY,
            double objPosZ,
            IList<TTriangle> result,
            ProjectionViewportCullingMode viewportCullingMode = ProjectionViewportCullingMode.TriangleCentroid,
            bool usePerspectiveFacing = false)
        {
            var parts = obj.ObjectParts;
            double perspectiveAdjustment = viewport.PerspectiveAdjustment;
            double objectZoom = viewport.ObjectZoom;
            float objectOffsetsZ = obj.ObjectOffsets?.z ?? 0f;
            float objectOffsetsX = obj.ObjectOffsets?.x ?? 0f;
            float objectOffsetsY = obj.ObjectOffsets?.y ?? 0f;
            string? objectName = obj.ObjectName;
            float zSortBias = obj.ZSortBias;
            int objectResultStart = result.Count;
            bool wholeObjectInvalid = false;
            bool hasProjectedVertex = false;
            double minProjectedX = double.PositiveInfinity;
            double maxProjectedX = double.NegativeInfinity;
            double minProjectedY = double.PositiveInfinity;
            double maxProjectedY = double.NegativeInfinity;

            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                var part = parts[partIndex];
                if (!part.IsVisible)
                    continue;

                var triangles = part.Triangles;
                string? partName = part.PartName;
                string projectedPartName = partName ?? string.Empty;
                bool useEffectRenderingPipeline =
                    RenderPipelineMarkers.ShouldUseEffectRenderingPipeline(objectName, partName);
                for (int triangleIndex = 0; triangleIndex < triangles.Count; triangleIndex++)
                {
                    var triangle = triangles[triangleIndex];
                    var normal = triangle.normal1;
                    var v1 = triangle.vert1;
                    if (!(triangle.noHidden ?? false))
                    {
                        // In mesh space the virtual eye is at the denominator's zero.
                        // The legacy central-ray test remains the default for existing callers.
                        double facing = usePerspectiveFacing
                            ? -normal.x * v1.x - normal.y * v1.y
                                + normal.z * (objPosZ + perspectiveAdjustment - v1.z)
                            : normal.z;
                        if (facing <= 0)
                            continue;
                    }

                    var v2 = triangle.vert2;
                    var v3 = triangle.vert3;

                    var (p1, rhw1) = ProjectVertex(
                        v1, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);
                    var (p2, rhw2) = ProjectVertex(
                        v2, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);
                    var (p3, rhw3) = ProjectVertex(
                        v3, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);
                    var (x1, y1) = p1;
                    var (x2, y2) = p2;
                    var (x3, y3) = p3;

                    if (double.IsNaN(x1) || double.IsNaN(x2) || double.IsNaN(x3))
                    {
                        wholeObjectInvalid |= viewportCullingMode == ProjectionViewportCullingMode.WholeObject;
                        continue;
                    }

                    if (viewportCullingMode == ProjectionViewportCullingMode.WholeObject)
                    {
                        hasProjectedVertex = true;
                        minProjectedX = Math.Min(minProjectedX, Math.Min(x1, Math.Min(x2, x3)));
                        maxProjectedX = Math.Max(maxProjectedX, Math.Max(x1, Math.Max(x2, x3)));
                        minProjectedY = Math.Min(minProjectedY, Math.Min(y1, Math.Min(y2, y3)));
                        maxProjectedY = Math.Max(maxProjectedY, Math.Max(y1, Math.Max(y2, y3)));
                    }

                    double xFactor = (x1 + x2 + x3) / 3;
                    double yFactor = (y1 + y2 + y3) / 3;

                    if (viewportCullingMode == ProjectionViewportCullingMode.TriangleCentroid
                        && !ProjectionMath.IsOnScreen(xFactor, yFactor, viewport))
                        continue;

                    var projected = triangleFactory();
                    projected.X1 = Convert.ToInt32(x1);
                    projected.Y1 = Convert.ToInt32(y1);
                    projected.X2 = Convert.ToInt32(x2);
                    projected.Y2 = Convert.ToInt32(y2);
                    projected.X3 = Convert.ToInt32(x3);
                    projected.Y3 = Convert.ToInt32(y3);
                    projected.CalculatedZ = (float)(((v1.z + v2.z + v3.z) / 3f) + objectOffsetsZ - objPosZ) + zSortBias;
                    projected.Normal = normal.z;
                    projected.TriangleAngle = triangle.angle;
                    projected.Color = triangle.Color ?? string.Empty;
                    projected.TextureId = triangle.TextureId;
                    projected.Uv1 = triangle.Uv1;
                    projected.Uv2 = triangle.Uv2;
                    projected.Uv3 = triangle.Uv3;
                    projected.Rhw1 = rhw1;
                    projected.Rhw2 = rhw2;
                    projected.Rhw3 = rhw3;
                    projected.IsLit = triangle.IsLit;
                    projected.MaterialMode = triangle.MaterialMode == TriangleMaterialMode.Legacy
                        && triangle.IsLit
                            ? TriangleMaterialMode.Lit
                            : triangle.MaterialMode;
                    projected.ViewPosition1 = ToViewPosition(v1, objectOffsetsX, objectOffsetsY, objectOffsetsZ);
                    projected.ViewPosition2 = ToViewPosition(v2, objectOffsetsX, objectOffsetsY, objectOffsetsZ);
                    projected.ViewPosition3 = ToViewPosition(v3, objectOffsetsX, objectOffsetsY, objectOffsetsZ);
                    Vector3 viewNormal = ToNormal(triangle.LightingNormal ?? normal);
                    projected.ViewNormal1 = viewNormal;
                    projected.ViewNormal2 = viewNormal;
                    projected.ViewNormal3 = viewNormal;
                    projected.DepthFadeColor = triangle.DepthFadeColor;
                    projected.DepthFadeAmount = triangle.DepthFadeAmount;
                    projected.PartName = projectedPartName;
                    projected.UseEffectRenderingPipeline = useEffectRenderingPipeline;
                    result.Add(projected);
                }
            }

            if (viewportCullingMode == ProjectionViewportCullingMode.WholeObject
                && (wholeObjectInvalid
                    || !hasProjectedVertex
                    || !ProjectedBoundsIntersectViewport(
                        minProjectedX,
                        maxProjectedX,
                        minProjectedY,
                        maxProjectedY)))
            {
                while (result.Count > objectResultStart)
                    result.RemoveAt(result.Count - 1);
            }
        }

        private bool ProjectedBoundsIntersectViewport(
            double minX,
            double maxX,
            double minY,
            double maxY)
        {
            const double marginFactor = 0.20;
            double horizontalMargin = viewport.ScreenWidth * marginFactor;
            double verticalMargin = viewport.ScreenHeight * marginFactor;
            return maxX >= -horizontalMargin
                && minX <= viewport.ScreenWidth + horizontalMargin
                && maxY >= -verticalMargin
                && minY <= viewport.ScreenHeight + verticalMargin;
        }

        private static Vector3 ToViewPosition(
            IVector3 vertex,
            float objectX,
            float objectY,
            float objectZ)
            // Projection defines local +Z as movement toward the camera:
            // denominator = -localZ + objectZ + perspective. Lighting must use
            // the same view-space convention or illuminated geometry is placed
            // behind its object anchor as it approaches the camera.
            => new(vertex.x + objectX, vertex.y + objectY, objectZ - vertex.z);

        private static Vector3 ToNormal(IVector3 normal)
        {
            var value = new Vector3(normal.x, normal.y, normal.z);
            return value.LengthSquared() > 0.000001f
                ? Vector3.Normalize(value)
                : Vector3.UnitZ;
        }

        public void ConvertCrashBoxesTo2d(
            IRenderable3dObject obj,
            double objPosX,
            double objPosY,
            double objPosZ,
            IList<TTriangle> result)
        {
            if (obj.CrashBoxes == null)
                return;

            double perspectiveAdjustment = viewport.PerspectiveAdjustment;
            double objectZoom = viewport.ObjectZoom;

            for (int boxIndex = 0; boxIndex < obj.CrashBoxes.Count; boxIndex++)
            {
                var crashBox = obj.CrashBoxes[boxIndex];
                if (crashBox.Count != 8)
                    continue;

                foreach (var (i1, i2, i3) in CrashBoxFaceTriangles)
                {
                    var v1 = crashBox[i1];
                    var v2 = crashBox[i2];
                    var v3 = crashBox[i3];
                    var (p1, rhw1) = ProjectVertex(
                        v1, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);
                    var (p2, rhw2) = ProjectVertex(
                        v2, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);
                    var (p3, rhw3) = ProjectVertex(
                        v3, objPosX, objPosY, objPosZ, perspectiveAdjustment, objectZoom);

                    if (double.IsNaN(p1.x) || double.IsNaN(p2.x) || double.IsNaN(p3.x))
                        continue;

                    if (!ProjectionMath.TryClampTriangleToViewport(
                            ref p1,
                            ref p2,
                            ref p3,
                            viewport,
                            DebugCrashBoxScreenMargin))
                    {
                        continue;
                    }

                    var projected = triangleFactory();
                    projected.X1 = (int)p1.x;
                    projected.Y1 = (int)p1.y;
                    projected.X2 = (int)p2.x;
                    projected.Y2 = (int)p2.y;
                    projected.X3 = (int)p3.x;
                    projected.Y3 = (int)p3.y;
                    projected.Color = "FF00FF";
                    projected.Normal = 1;
                    projected.CalculatedZ = (v1.z + v2.z + v3.z) / 3f;
                    projected.Rhw1 = rhw1;
                    projected.Rhw2 = rhw2;
                    projected.Rhw3 = rhw3;
                    projected.PartName = $"CrashBox-{obj.ObjectName}";
                    result.Add(projected);
                }
            }
        }

        private ((double x, double y) point, float reciprocalW) ProjectVertex(
            IVector3 vertex,
            double objPosX,
            double objPosY,
            double objPosZ,
            double perspectiveAdjustment,
            double objectZoom)
        {
            double denominator = -vertex.z + objPosZ + perspectiveAdjustment;
            if (denominator <= 1.0)
                return ((double.NaN, double.NaN), 0f);

            double factor = perspectiveAdjustment / denominator;
            return ((
                vertex.x * factor * objectZoom + objPosX,
                vertex.y * factor * objectZoom + objPosY),
                (float)factor);
        }

    }
}
