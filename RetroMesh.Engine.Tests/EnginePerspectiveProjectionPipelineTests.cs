
namespace RetroMesh.Engine.Tests;

[TestClass]
public class EnginePerspectiveProjectionPipelineTests
{
    [TestMethod]
    public void ConvertObjectTo2d_ProjectsVisibleTriangles()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();

        pipeline.ConvertObjectTo2d(
            CreateRenderableObject(),
            objPosX: 500,
            objPosY: 400,
            objPosZ: 0,
            result);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(480, result[0].X1);
        Assert.AreEqual(380, result[0].Y1);
        Assert.AreEqual(520, result[0].X2);
        Assert.AreEqual(380, result[0].Y2);
        Assert.AreEqual(500, result[0].X3);
        Assert.AreEqual(420, result[0].Y3);
        Assert.AreEqual("Main", result[0].PartName);
        Assert.AreEqual("ffffff", result[0].Color);
        Assert.AreEqual("bed.top.texture", result[0].TextureId);
        Assert.AreEqual(new TextureCoordinate(0f, 0f), result[0].Uv1);
        Assert.AreEqual(new TextureCoordinate(1f, 0f), result[0].Uv2);
        Assert.AreEqual(new TextureCoordinate(0.5f, 1f), result[0].Uv3);
        Assert.IsTrue(result[0].Rhw1 > 0f);
        Assert.IsTrue(result[0].Rhw2 > 0f);
        Assert.IsTrue(result[0].Rhw3 > 0f);
        Assert.IsFalse(result[0].IsLit);
        Assert.AreEqual(new System.Numerics.Vector3(-10, -10, 0), result[0].ViewPosition1);
        Assert.AreEqual(System.Numerics.Vector3.UnitZ, result[0].ViewNormal1);
    }

    [TestMethod]
    public void ConvertObjectTo2d_CullsByGeometricFaceNormalNotAuthoredLightingNormal()
    {
        Engine3dObject obj = CreateRenderableObject(isLit: true);
        ITriangleMeshWithColorAndTexture triangle = obj.ObjectParts[0].Triangles[0];
        triangle.noHidden = false;
        triangle.LightingNormal = new EngineVector3(0f, 0f, -1f);
        obj.Rotation = new EngineVector3();

        new ObjectFrameTransformer().RotateObjectGeometry(obj);

        Assert.AreEqual(1f, triangle.normal1.z, 0.001f,
            "Visibility must follow transformed winding even when a separate shading normal faces away.");
        Assert.AreEqual(-1f, triangle.LightingNormal.z, 0.001f,
            "The authored shading normal must remain independent from the culling normal.");

        var projected = new List<ProjectedTriangleMesh>();
        CreatePipeline().ConvertObjectTo2d(obj, 500, 400, 0, projected);

        Assert.AreEqual(1, projected.Count,
            "A front-facing facade triangle must not disappear because of its lighting normal.");
        Assert.AreEqual(-System.Numerics.Vector3.UnitZ, projected[0].ViewNormal1,
            "Lighting must still consume the authored shading normal.");
    }

    [TestMethod]
    public void ConvertObjectTo2d_PropagatesOptInLightingFlag()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();

        pipeline.ConvertObjectTo2d(
            CreateRenderableObject(isLit: true),
            objPosX: 500,
            objPosY: 400,
            objPosZ: 0,
            result);

        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result[0].IsLit);
        Assert.AreEqual(TriangleMaterialMode.Lit, result[0].MaterialMode);
    }

    [TestMethod]
    public void ConvertObjectTo2d_UsesProjectionDepthConventionForLightingPosition()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();
        Engine3dObject obj = CreateRenderableObject(isLit: true);
        obj.ObjectOffsets = new EngineVector3(0, 0, 200);
        obj.ObjectParts[0].Triangles[0].vert1.z = 30f;

        pipeline.ConvertObjectTo2d(
            obj,
            objPosX: 500,
            objPosY: 400,
            objPosZ: 200,
            result);

        Assert.AreEqual(170f, result.Single().ViewPosition1.Z, 0.001f);
    }

    [TestMethod]
    public void ConvertObjectTo2d_PropagatesExplicitEmissiveMaterial()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();
        Engine3dObject obj = CreateRenderableObject();
        var triangle = (EngineTriangleMeshWithColor)obj.ObjectParts[0].Triangles[0];
        triangle.MaterialMode = TriangleMaterialMode.Emissive;
        triangle.LightingNormal = new EngineVector3(0, 1, 0);

        pipeline.ConvertObjectTo2d(obj, 500, 400, 0, result);

        Assert.AreEqual(TriangleMaterialMode.Emissive, result.Single().MaterialMode);
        Assert.AreEqual(System.Numerics.Vector3.UnitY, result.Single().ViewNormal1);
    }

    [TestMethod]
    public void ConvertObjectTo2d_MarksDynamicEffectParts()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();

        pipeline.ConvertObjectTo2d(
            CreateRenderableObject(partName: RenderPipelineMarkers.MuzzleFlashPartName),
            objPosX: 500,
            objPosY: 400,
            objPosZ: 0,
            result);

        Assert.AreEqual(1, result.Count);
        Assert.IsTrue(result[0].UseEffectRenderingPipeline);
    }

    [TestMethod]
    public void ConvertCrashBoxesTo2d_ProjectsActualDebugFaces()
    {
        var pipeline = CreatePipeline();
        var result = new List<ProjectedTriangleMesh>();
        var obj = CreateRenderableObject();
        obj.ObjectName = "Surface";
        obj.CrashBoxes = new List<List<IVector3>>
        {
            MeshGeometryOperations.GenerateCrashBoxCorners(
                new EngineVector3(-50f, -50f, -50f),
                new EngineVector3(50f, 50f, 50f),
                static (x, y, z) => new EngineVector3(x, y, z))
                .Cast<IVector3>()
                .ToList()
        };

        pipeline.ConvertCrashBoxesTo2d(
            obj,
            objPosX: 500,
            objPosY: 400,
            objPosZ: 0,
            result);

        Assert.IsTrue(result.Count > 0);
        Assert.IsTrue(result.All(t => t.PartName == "CrashBox-Surface"));
        Assert.IsTrue(result.All(t => t.Color == "FF00FF"));
    }

    [TestMethod]
    public void EstimateTriangleCapacity_UsesClientVisibilityPredicateWithoutAllocatingFilteredObjects()
    {
        var pipeline = CreatePipeline();
        var objects = new List<IRenderable3dObject>
        {
            CreateRenderableObject(),
            CreateRenderableObject("Hidden"),
            CreateRenderableObject()
        };

        int capacity = pipeline.EstimateTriangleCapacity(
            objects,
            obj => obj.ObjectName != "Hidden",
            includeCrashBoxDebug: null);

        Assert.AreEqual(4, capacity);
    }

    [TestMethod]
    public void PerspectiveWorldProjector_UsesInjectedVisibilityAndRenderPosition()
    {
        var projector = new PerspectiveWorldProjector<Engine3dObject, ProjectedTriangleMesh>(
            new ProjectionViewport(
                screenWidth: 1000,
                screenHeight: 800,
                perspectiveAdjustment: 1500,
                objectZoom: 2),
            static () => new ProjectedTriangleMesh(),
            static (Engine3dObject obj, IProjectionViewport viewport, out RenderPosition position) =>
            {
                position = new RenderPosition(viewport.ScreenCenterX, viewport.ScreenCenterY, 0);
                return true;
            },
            static obj => obj.ObjectName != "Hidden",
            static _ => false);
        var reusable = new List<ProjectedTriangleMesh>(capacity: 1);

        var result = projector.ProjectToTriangles(
            new List<Engine3dObject>
            {
                CreateRenderableObject(),
                CreateRenderableObject("Hidden")
            },
            currentFrame: 1,
            reusable);

        Assert.AreSame(reusable, result);
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual("Main", result[0].PartName);
        Assert.IsTrue(result.Capacity >= 2);
    }

    [TestMethod]
    public void ConvertObjectTo2d_WholeObjectMode_KeepsEveryTriangleWhenObjectBoundsOverlapViewport()
    {
        var pipeline = CreatePipeline();
        var obj = CreateRenderableObject();
        obj.ObjectParts[0].Triangles.Add(CreateTriangleAtX(400f));

        var legacyResult = new List<ProjectedTriangleMesh>();
        pipeline.ConvertObjectTo2d(obj, 500, 400, 0, legacyResult);

        var wholeObjectResult = new List<ProjectedTriangleMesh>();
        pipeline.ConvertObjectTo2d(
            obj,
            500,
            400,
            0,
            wholeObjectResult,
            ProjectionViewportCullingMode.WholeObject);

        Assert.AreEqual(1, legacyResult.Count);
        Assert.AreEqual(2, wholeObjectResult.Count);
    }

    [TestMethod]
    public void ConvertObjectTo2d_WholeObjectMode_CullsEveryTriangleWhenProjectionIsInvalid()
    {
        var pipeline = CreatePipeline();
        var obj = CreateRenderableObject();
        obj.ObjectParts[0].Triangles.Add(CreateTriangleAtX(40f));
        obj.ObjectParts[0].Triangles[1].vert1.z = 1500f;

        var result = new List<ProjectedTriangleMesh>();
        pipeline.ConvertObjectTo2d(
            obj,
            500,
            400,
            0,
            result,
            ProjectionViewportCullingMode.WholeObject);

        Assert.AreEqual(0, result.Count);
    }

    [TestMethod]
    public void PerspectiveWorldProjector_ResolvesWholeObjectCullingPerObject()
    {
        var projector = new PerspectiveWorldProjector<Engine3dObject, ProjectedTriangleMesh>(
            new ProjectionViewport(1000, 800, 1500, 2),
            static () => new ProjectedTriangleMesh(),
            static (Engine3dObject obj, IProjectionViewport viewport, out RenderPosition position) =>
            {
                position = new RenderPosition(viewport.ScreenCenterX, viewport.ScreenCenterY, 0);
                return true;
            },
            resolveViewportCullingMode: static _ => ProjectionViewportCullingMode.WholeObject);
        var obj = CreateRenderableObject();
        obj.ObjectParts[0].Triangles.Add(CreateTriangleAtX(400f));

        List<ProjectedTriangleMesh> result = projector.ProjectToTriangles([obj], currentFrame: 1);

        Assert.AreEqual(2, result.Count);
    }

    private static PerspectiveProjectionPipeline<ProjectedTriangleMesh> CreatePipeline()
    {
        return new PerspectiveProjectionPipeline<ProjectedTriangleMesh>(
            new ProjectionViewport(
                screenWidth: 1000,
                screenHeight: 800,
                perspectiveAdjustment: 1500,
                objectZoom: 2),
            static () => new ProjectedTriangleMesh());
    }

    private static Engine3dObject CreateRenderableObject(
        string partName = "Main",
        bool isLit = false)
    {
        return new Engine3dObject
        {
            ObjectId = 1,
            ObjectName = partName,
            ObjectOffsets = new EngineVector3(),
            WorldPosition = new EngineVector3(),
            CrashBoxes = new List<List<IVector3>>(),
            ObjectParts = new List<I3dObjectPart>
            {
                new Engine3dObjectPart
                {
                    PartName = partName,
                    IsVisible = true,
                    Triangles = new List<ITriangleMeshWithColorAndTexture>
                    {
                        new EngineTriangleMeshWithColor
                        {
                            Color = "ffffff",
                            TextureId = "bed.top.texture",
                            Uv1 = new TextureCoordinate(0f, 0f),
                            Uv2 = new TextureCoordinate(1f, 0f),
                            Uv3 = new TextureCoordinate(0.5f, 1f),
                            IsLit = isLit,
                            noHidden = true,
                            normal1 = new EngineVector3(0f, 0f, 1f),
                            vert1 = new EngineVector3(-10f, -10f, 0f),
                            vert2 = new EngineVector3(10f, -10f, 0f),
                            vert3 = new EngineVector3(0f, 10f, 0f)
                        }
                    }
                }
            }
        };
    }

    private static EngineTriangleMeshWithColor CreateTriangleAtX(float x)
    {
        return new EngineTriangleMeshWithColor
        {
            Color = "ffffff",
            noHidden = true,
            normal1 = new EngineVector3(0f, 0f, 1f),
            vert1 = new EngineVector3(x - 10f, -10f, 0f),
            vert2 = new EngineVector3(x + 10f, -10f, 0f),
            vert3 = new EngineVector3(x, 10f, 0f)
        };
    }

    private sealed class EngineTriangleMeshWithColor : EngineTriangleMesh, ITriangleMeshWithColorAndTexture
    {
        public string? Color { get; set; }
        public string? TextureId { get; set; }
        public TextureCoordinate Uv1 { get; set; }
        public TextureCoordinate Uv2 { get; set; }
        public TextureCoordinate Uv3 { get; set; }
        public bool IsLit { get; set; }
        public TriangleMaterialMode MaterialMode { get; set; }
        public IVector3? LightingNormal { get; set; }
    }
}
