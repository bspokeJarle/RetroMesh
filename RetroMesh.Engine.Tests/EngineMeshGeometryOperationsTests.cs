
namespace RetroMesh.Engine.Tests;

[TestClass]
public class EngineMeshGeometryOperationsTests
{
    [TestMethod]
    public void MeshMorphAnimation_InterpolatesPositionsWithoutChangingSurfaceData()
    {
        var sourcePart = CreateMorphPart(0f, "source.texture");
        var targetPart = CreateMorphPart(10f, "target.texture");
        var destination = CreateMorphPart(0f, "source.texture");

        MeshMorphAnimation.Apply(
            destination,
            MeshMorphTarget.Capture(sourcePart),
            MeshMorphTarget.Capture(targetPart),
            0.25f);

        Assert.AreEqual(2.5f, destination.Triangles[0].vert1.y, 0.001f);
        Assert.AreEqual(3.5f, destination.Triangles[0].vert2.y, 0.001f);
        Assert.AreEqual("source.texture", destination.Triangles[0].TextureId);
        Assert.AreEqual(new TextureCoordinate(1, 0), destination.Triangles[0].Uv2);
    }

    [TestMethod]
    public void MeshMorphAnimation_ClampsAmountToTargetRange()
    {
        var sourcePart = CreateMorphPart(0f, "source.texture");
        var targetPart = CreateMorphPart(10f, "target.texture");
        var destination = CreateMorphPart(99f, "destination.texture");
        var source = MeshMorphTarget.Capture(sourcePart);
        var target = MeshMorphTarget.Capture(targetPart);

        MeshMorphAnimation.Apply(destination, source, target, -1f);
        Assert.AreEqual(0f, destination.Triangles[0].vert1.y, 0.001f);

        MeshMorphAnimation.Apply(destination, source, target, 2f);
        Assert.AreEqual(10f, destination.Triangles[0].vert1.y, 0.001f);
        Assert.AreEqual("destination.texture", destination.Triangles[0].TextureId);
    }

    [TestMethod]
    public void MeshMorphAnimation_RejectsDifferentTriangleTopology()
    {
        var source = MeshMorphTarget.Capture(CreateMorphPart(0f, "source.texture"));
        var target = MeshMorphTarget.Capture(CreateMorphPart(10f, "target.texture"));
        var destination = new Engine3dObjectPart();

        var exception = Assert.ThrowsException<ArgumentException>(
            () => MeshMorphAnimation.Apply(destination, source, target, 0.5f));

        StringAssert.Contains(exception.Message, "same triangle topology");
    }

    [TestMethod]
    public void MeshMorphTarget_CaptureIsIndependentOfLaterSourceChanges()
    {
        var sourcePart = CreateMorphPart(3f, "source.texture");
        var captured = MeshMorphTarget.Capture(sourcePart);
        sourcePart.Triangles[0].vert1.y = 100f;
        var destination = CreateMorphPart(0f, "destination.texture");

        MeshMorphAnimation.Apply(destination, captured, captured, 0.5f);

        Assert.AreEqual(3f, destination.Triangles[0].vert1.y, 0.001f);
    }

    [TestMethod]
    public void CreateTexturedTriangleFacing_ReversesWindingAndKeepsUvsWithVertices()
    {
        var v1 = new EngineVector3(0, 0, 0);
        var v2 = new EngineVector3(1, 0, 0);
        var v3 = new EngineVector3(0, 1, 0);
        var uv1 = new TextureCoordinate(0, 0);
        var uv2 = new TextureCoordinate(1, 0);
        var uv3 = new TextureCoordinate(0, 1);

        var triangle = MeshGeometryOperations.CreateTexturedTriangleFacing(
            v1, v2, v3,
            new EngineVector3(0, 0, -1),
            "FFFFFF",
            "test.texture",
            uv1, uv2, uv3,
            static () => new EngineTriangleMeshWithColor());

        Assert.AreSame(v1, triangle.vert1);
        Assert.AreSame(v3, triangle.vert2);
        Assert.AreSame(v2, triangle.vert3);
        Assert.AreEqual(uv1, triangle.Uv1);
        Assert.AreEqual(uv3, triangle.Uv2);
        Assert.AreEqual(uv2, triangle.Uv3);
        Assert.AreEqual("test.texture", triangle.TextureId);
        Assert.IsFalse(triangle.noHidden);
    }

    [TestMethod]
    public void ApplyScaleToObject_ScalesSharedVerticesOnlyOnceAndScalesCrashBoxes()
    {
        var shared = new EngineVector3(1f, 2f, 3f);
        var obj = new Engine3dObject
        {
            ObjectId = 1,
            ObjectParts = new List<I3dObjectPart>
            {
                new Engine3dObjectPart
                {
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            vert1 = shared,
                            vert2 = shared,
                            vert3 = new EngineVector3(2f, 3f, 4f)
                        }
                    }
                }
            },
            CrashBoxes = new List<List<IVector3>>
            {
                new()
                {
                    new EngineVector3(1f, 2f, 3f),
                    new EngineVector3(4f, 5f, 6f)
                }
            }
        };

        MeshGeometryOperations.ApplyScaleToObject(
            obj,
            2f,
            static v => new EngineVector3(v.x, v.y, v.z));

        Assert.AreEqual(2f, shared.x, 0.001f);
        Assert.AreEqual(4f, shared.y, 0.001f);
        Assert.AreEqual(6f, shared.z, 0.001f);
        Assert.AreEqual(8f, obj.CrashBoxes[0][1].x, 0.001f);
        Assert.AreEqual(10f, obj.CrashBoxes[0][1].y, 0.001f);
        Assert.AreEqual(12f, obj.CrashBoxes[0][1].z, 0.001f);
    }

    private static Engine3dObjectPart CreateMorphPart(float yOffset, string textureId)
    {
        return new Engine3dObjectPart
        {
            Triangles =
            [
                new EngineTriangleMeshWithColor
                {
                    vert1 = new EngineVector3(0, yOffset, 0),
                    vert2 = new EngineVector3(1, yOffset + 1, 0),
                    vert3 = new EngineVector3(0, yOffset + 2, 1),
                    TextureId = textureId,
                    Uv1 = new TextureCoordinate(0, 0),
                    Uv2 = new TextureCoordinate(1, 0),
                    Uv3 = new TextureCoordinate(0, 1)
                }
            ]
        };
    }

    [TestMethod]
    public void NormalizeSurfaceFootprintPivot_MovesMainMeshAndKeepsShadowGroundPlanePinned()
    {
        var obj = new Engine3dObject
        {
            ObjectId = 2,
            ObjectParts = new List<I3dObjectPart>
            {
                new Engine3dObjectPart
                {
                    IsVisible = true,
                    PartName = "Main",
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            vert1 = new EngineVector3(10f, 4f, 10f),
                            vert2 = new EngineVector3(30f, 6f, 10f),
                            vert3 = new EngineVector3(200f, 80f, 110f)
                        }
                    }
                },
                new Engine3dObjectPart
                {
                    IsVisible = false,
                    PartName = "Shadow",
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            vert1 = new EngineVector3(10f, 4f, 0f),
                            vert2 = new EngineVector3(30f, 6f, 0f),
                            vert3 = new EngineVector3(20f, 5f, 20f)
                        }
                    }
                }
            },
            CrashBoxes = new List<List<IVector3>>
            {
                new()
                {
                    new EngineVector3(10f, 4f, 10f),
                    new EngineVector3(30f, 6f, 20f)
                }
            }
        };

        MeshGeometryOperations.NormalizeSurfaceFootprintPivot(
            obj,
            static v => new EngineVector3(v.x, v.y, v.z));

        Assert.IsTrue(obj.UseSurfaceFootprintPivot);
        Assert.AreEqual(-10f, obj.ObjectParts[0].Triangles[0].vert1.x, 0.001f);
        Assert.AreEqual(-1f, obj.ObjectParts[0].Triangles[0].vert1.y, 0.001f);
        Assert.AreEqual(0f, obj.ObjectParts[0].Triangles[0].vert1.z, 0.001f);
        Assert.AreEqual(0f, obj.ObjectParts[1].Triangles[0].vert1.z, 0.001f);
        Assert.AreEqual(20f, obj.ObjectParts[1].Triangles[0].vert3.z, 0.001f);
        Assert.AreEqual(-10f, obj.CrashBoxes[0][0].x, 0.001f);
        Assert.AreEqual(0f, obj.CrashBoxes[0][0].z, 0.001f);
    }

    [TestMethod]
    public void AddSimplifiedShadowPart_AddsInvisibleShadowWithGroundPlaneTriangles()
    {
        var obj = new Engine3dObject
        {
            ObjectId = 3,
            ObjectParts = new List<I3dObjectPart>
            {
                new Engine3dObjectPart
                {
                    IsVisible = true,
                    PartName = "Main",
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            vert1 = new EngineVector3(-5f, -5f, 0f),
                            vert2 = new EngineVector3(5f, -5f, 0f),
                            vert3 = new EngineVector3(0f, 5f, 10f)
                        }
                    }
                }
            }
        };

        MeshGeometryOperations.AddSimplifiedShadowPart(
            obj,
            static () => new Engine3dObjectPart(),
            static () => new EngineTriangleMeshWithColor(),
            static (x, y, z) => new EngineVector3(x, y, z),
            useFlatQuad: true);

        var shadow = obj.ObjectParts.Single(part => part.PartName == "Shadow");
        Assert.IsFalse(shadow.IsVisible);
        Assert.IsTrue(shadow.Triangles.Count > 0);
        Assert.IsTrue(shadow.Triangles.All(t => Math.Abs(t.vert1.z) < 0.001f
            && Math.Abs(t.vert2.z) < 0.001f
            && Math.Abs(t.vert3.z) < 0.001f));
    }

    [TestMethod]
    public void GenerateCrashBoxCorners_UsesExistingCornerOrder()
    {
        var corners = MeshGeometryOperations.GenerateCrashBoxCorners(
            new EngineVector3(1f, 2f, 3f),
            new EngineVector3(4f, 5f, 6f),
            static (x, y, z) => new EngineVector3(x, y, z));

        Assert.AreEqual(8, corners.Count);
        Assert.AreEqual(1f, corners[0].x, 0.001f);
        Assert.AreEqual(5f, corners[0].y, 0.001f);
        Assert.AreEqual(3f, corners[0].z, 0.001f);
        Assert.AreEqual(1f, corners[7].x, 0.001f);
        Assert.AreEqual(2f, corners[7].y, 0.001f);
        Assert.AreEqual(6f, corners[7].z, 0.001f);
    }

    [TestMethod]
    public void CheckAabbOverlap_ReturnsFalseForEmptyBoxes()
    {
        bool overlaps = MeshGeometryOperations.CheckAabbOverlap(
            Array.Empty<IVector3>(),
            new List<IVector3>
            {
                new EngineVector3(0f, 0f, 0f),
                new EngineVector3(1f, 1f, 1f)
            },
            0f,
            0f,
            0f,
            out _,
            out _);

        Assert.IsFalse(overlaps);
    }

    [TestMethod]
    public void GenerateTriangleAabbCrashBox_UsesTriangleExtents()
    {
        var triangle = new EngineTriangleMeshWithColor
        {
            vert1 = new EngineVector3(-2f, 4f, 8f),
            vert2 = new EngineVector3(5f, -6f, 1f),
            vert3 = new EngineVector3(3f, 2f, 12f)
        };

        var boxes = MeshGeometryOperations.GenerateTriangleAabbCrashBox(
            triangle,
            static (x, y, z) => new EngineVector3(x, y, z));

        Assert.AreEqual(1, boxes.Count);
        Assert.AreEqual(8, boxes[0].Count);

        var bounds = AabbBounds.FromPoints(boxes[0]);
        Assert.AreEqual(-2f, bounds.MinX, 0.001f);
        Assert.AreEqual(5f, bounds.MaxX, 0.001f);
        Assert.AreEqual(-6f, bounds.MinY, 0.001f);
        Assert.AreEqual(4f, bounds.MaxY, 0.001f);
        Assert.AreEqual(1f, bounds.MinZ, 0.001f);
        Assert.AreEqual(12f, bounds.MaxZ, 0.001f);
    }

    [TestMethod]
    public void ApplyPositiveRotationOffsetToTriangle_AppliesOnlyPositiveOffsets()
    {
        var triangle = new EngineTriangleMeshWithColor
        {
            vert1 = new EngineVector3(1f, 2f, 3f),
            vert2 = new EngineVector3(4f, 5f, 6f),
            vert3 = new EngineVector3(7f, 8f, 9f)
        };

        MeshGeometryOperations.ApplyPositiveRotationOffsetToTriangle(
            triangle,
            offsetX: 10f,
            offsetY: -20f,
            offsetZ: 30f);

        Assert.AreEqual(11f, triangle.vert1.x, 0.001f);
        Assert.AreEqual(2f, triangle.vert1.y, 0.001f);
        Assert.AreEqual(33f, triangle.vert1.z, 0.001f);
        Assert.AreEqual(17f, triangle.vert3.x, 0.001f);
        Assert.AreEqual(8f, triangle.vert3.y, 0.001f);
        Assert.AreEqual(39f, triangle.vert3.z, 0.001f);
    }

    [TestMethod]
    public void GetObjectCentroid_AveragesAllTriangleVertices()
    {
        var obj = new Engine3dObject
        {
            ObjectId = 4,
            ObjectParts = new List<I3dObjectPart>
            {
                new Engine3dObjectPart
                {
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            vert1 = new EngineVector3(0f, 0f, 0f),
                            vert2 = new EngineVector3(6f, 0f, 0f),
                            vert3 = new EngineVector3(0f, 6f, 6f)
                        }
                    }
                }
            }
        };

        var centroid = MeshGeometryOperations.GetObjectCentroid(
            obj,
            static (x, y, z) => new EngineVector3(x, y, z));

        Assert.AreEqual(2f, centroid.x, 0.001f);
        Assert.AreEqual(2f, centroid.y, 0.001f);
        Assert.AreEqual(2f, centroid.z, 0.001f);
    }

    private sealed class EngineTriangleMeshWithColor : EngineTriangleMesh, ITriangleMeshWithColorAndTexture
    {
        public string? Color { get; set; }
        public string? TextureId { get; set; }
        public TextureCoordinate Uv1 { get; set; }
        public TextureCoordinate Uv2 { get; set; }
        public TextureCoordinate Uv3 { get; set; }
    }
}
