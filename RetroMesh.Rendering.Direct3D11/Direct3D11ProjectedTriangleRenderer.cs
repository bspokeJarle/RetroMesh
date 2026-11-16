using RetroMesh.Engine;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace RetroMesh.Rendering.Direct3D11;

public readonly record struct Direct3D11RenderTimings(
    double SortMs,
    double BuildMs,
    double BufferMs,
    double UploadMs,
    double SetupMs,
    double DrawMs,
    double PresentMs,
    int TriangleCount,
    int BatchCount,
    int UploadBytes,
    bool BufferResized);

public readonly record struct Direct3D11DepthOrderCounters(
    long SortCalls,
    long AscendingCalls,
    long DescendingCalls,
    long MixedCalls,
    long EqualOnlyCalls,
    long Triangles);

public sealed class Direct3D11ProjectedTriangleRenderer :
    IProjectedTriangleRenderer<ProjectedTriangleMesh>, IDisposable
{
    private static readonly FeatureLevel[] FeatureLevels =
    [
        FeatureLevel.Level_11_1,
        FeatureLevel.Level_11_0,
        FeatureLevel.Level_10_1,
        FeatureLevel.Level_10_0
    ];

    private const int InitialTriangleCapacity = 1024;
    private const int SwapChainBufferCount = 2;
    private const uint PreferredMultisampleCount = 4;
    private const string ShaderResourceName = "RetroMesh.Rendering.Direct3D11.Shaders.ProjectedTriangle.hlsl";
    private static readonly int VertexStride = Marshal.SizeOf<GpuVertex>();
    private readonly List<GpuVertex> vertices = new(InitialTriangleCapacity * 3);
    private readonly List<GpuVertex> shadowVertices = new(InitialTriangleCapacity * 3);
    private readonly TriangleDrawBatchBuilder batchBuilder = new();
    private readonly TriangleDrawBatchBuilder shadowBatchBuilder = new();
    private Direct3D11TextureRegistry textureRegistry = null!;
    private readonly IDXGIFactory2 factory;
    private readonly ID3D11Device device;
    private readonly ID3D11DeviceContext context;
    private readonly IDXGISwapChain1 swapChain;
    private readonly ID3D11VertexShader vertexShader;
    private readonly ID3D11PixelShader pixelShader;
    private readonly ID3D11VertexShader shadowVertexShader;
    private readonly ID3D11PixelShader shadowPixelShader;
    private readonly ID3D11InputLayout inputLayout;
    private readonly ID3D11SamplerState pointSampler;
    private readonly ID3D11SamplerState linearSampler;
    private readonly ID3D11SamplerState anisotropicSampler;
    private readonly ID3D11SamplerState shadowSampler;
    private readonly ID3D11RasterizerState rasterizerState;
    private readonly ID3D11RasterizerState shadowRasterizerState;
    private readonly ID3D11BlendState blendState;
    private readonly ID3D11DepthStencilState depthStencilState;
    private readonly ID3D11Buffer lightingBuffer;
    private readonly ID3D11Buffer shadowConstantsBuffer;
    private readonly ShadowMapSlot?[] shadowMapSlots = new ShadowMapSlot?[RenderShadowLightSelection.MaximumShadowCastingLights];
    private readonly List<RenderLight> lights = new(8);
    private ID3D11Texture2D? backBuffer;
    private ID3D11RenderTargetView? renderTarget;
    private ID3D11Texture2D? depthBuffer;
    private ID3D11DepthStencilView? depthStencilView;
    private ID3D11Texture2D? multisampleColorBuffer;
    private ID3D11RenderTargetView? multisampleRenderTarget;
    private ID3D11Texture2D? multisampleDepthBuffer;
    private ID3D11DepthStencilView? multisampleDepthStencilView;
    private ID3D11Buffer? vertexBuffer;
    private ID3D11Buffer? shadowVertexBuffer;
    private int vertexCapacity;
    private int shadowVertexCapacity;
    private int width;
    private int height;
    private int projectionWidth;
    private int projectionHeight;
    private bool hasExplicitProjectionSize;
    private bool disposed;
    private int renderingTriangleCount;
    private int nearPlaneTriangleCount;
    private long depthSortCalls;
    private long depthSortAscendingCalls;
    private long depthSortDescendingCalls;
    private long depthSortMixedCalls;
    private long depthSortEqualOnlyCalls;
    private long depthSortTriangleCount;
    private bool depthOrderCountersEnabled;
    private readonly uint multisampleCount;

    public Direct3D11ProjectedTriangleRenderer(nint windowHandle, int width, int height)
    {
        if (windowHandle == 0)
            throw new ArgumentException("A valid child-window handle is required.", nameof(windowHandle));

        this.width = Math.Max(1, width);
        this.height = Math.Max(1, height);
        projectionWidth = this.width;
        projectionHeight = this.height;

        var created = new Stack<IDisposable>();
        try
        {
            factory = CreateDXGIFactory1<IDXGIFactory2>();
            created.Push(factory);
            DeviceCreationFlags flags = DeviceCreationFlags.BgraSupport;
            D3D11CreateDevice(
                IntPtr.Zero,
                DriverType.Hardware,
                flags,
                FeatureLevels,
                out device,
                out FeatureLevel featureLevel,
                out context).CheckError();
            created.Push(context);
            created.Push(device);
            FeatureLevel = featureLevel;
            multisampleCount =
                device.CheckMultisampleQualityLevels(Format.B8G8R8A8_UNorm, PreferredMultisampleCount) > 0
                && device.CheckMultisampleQualityLevels(Format.D32_Float, PreferredMultisampleCount) > 0
                    ? PreferredMultisampleCount
                    : 1;

            var swapChainDescription = new SwapChainDescription1
            {
                Width = (uint)this.width,
                Height = (uint)this.height,
                Format = Format.B8G8R8A8_UNorm,
                Stereo = false,
                SampleDescription = new SampleDescription(1, 0),
                BufferUsage = Usage.RenderTargetOutput,
                BufferCount = SwapChainBufferCount,
                Scaling = Scaling.Stretch,
                SwapEffect = SwapEffect.FlipDiscard,
                AlphaMode = AlphaMode.Ignore
            };
            swapChain = factory.CreateSwapChainForHwnd(device, windowHandle, swapChainDescription);
            created.Push(swapChain);
            factory.MakeWindowAssociation(windowHandle, WindowAssociationFlags.IgnoreAltEnter);

            ReadOnlyMemory<byte> vertexBytecode = CompileEmbeddedShader("VSMain", "vs_5_0");
            ReadOnlyMemory<byte> pixelBytecode = CompileEmbeddedShader("PSMain", "ps_5_0");
            ReadOnlyMemory<byte> shadowVertexBytecode = CompileEmbeddedShader("ShadowVS", "vs_5_0");
            ReadOnlyMemory<byte> shadowPixelBytecode = CompileEmbeddedShader("ShadowPS", "ps_5_0");
            vertexShader = device.CreateVertexShader(vertexBytecode.Span);
            created.Push(vertexShader);
            pixelShader = device.CreatePixelShader(pixelBytecode.Span);
            created.Push(pixelShader);
            shadowVertexShader = device.CreateVertexShader(shadowVertexBytecode.Span);
            created.Push(shadowVertexShader);
            shadowPixelShader = device.CreatePixelShader(shadowPixelBytecode.Span);
            created.Push(shadowPixelShader);
            inputLayout = device.CreateInputLayout(
            [
                new InputElementDescription("POSITION", 0, Format.R32G32_Float, 0, 0),
                new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 8, 0),
                new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
                new InputElementDescription("TEXCOORD", 1, Format.R32_Float, 32, 0),
                new InputElementDescription("TEXCOORD", 2, Format.R32_Float, 36, 0),
                new InputElementDescription("TEXCOORD", 3, Format.R32G32B32_Float, 40, 0),
                new InputElementDescription("TEXCOORD", 4, Format.R32G32B32_Float, 52, 0),
                new InputElementDescription("TEXCOORD", 5, Format.R32_Float, 64, 0),
                new InputElementDescription("TEXCOORD", 6, Format.R32G32B32_Float, 68, 0),
                new InputElementDescription("TEXCOORD", 7, Format.R32_Float, 80, 0)
            ], vertexBytecode.Span);
            created.Push(inputLayout);

            pointSampler = device.CreateSamplerState(new SamplerDescription
            {
                Filter = Filter.MinMagMipPoint,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunc = ComparisonFunction.Never,
                MinLOD = 0,
                MaxLOD = float.MaxValue
            });
            created.Push(pointSampler);
            linearSampler = device.CreateSamplerState(new SamplerDescription
            {
                Filter = Filter.MinMagLinearMipPoint,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunc = ComparisonFunction.Never,
                MinLOD = 0,
                MaxLOD = float.MaxValue
            });
            created.Push(linearSampler);
            anisotropicSampler = device.CreateSamplerState(new SamplerDescription
            {
                Filter = Filter.Anisotropic,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunc = ComparisonFunction.Never,
                MaxAnisotropy = 8,
                MinLOD = 0,
                MaxLOD = float.MaxValue
            });
            created.Push(anisotropicSampler);
            shadowSampler = device.CreateSamplerState(new SamplerDescription
            {
                Filter = Filter.ComparisonMinMagLinearMipPoint,
                AddressU = TextureAddressMode.Border,
                AddressV = TextureAddressMode.Border,
                AddressW = TextureAddressMode.Border,
                ComparisonFunc = ComparisonFunction.LessEqual,
                BorderColor = new Color4(1f, 1f, 1f, 1f),
                MinLOD = 0,
                MaxLOD = float.MaxValue
            });
            created.Push(shadowSampler);
            rasterizerState = device.CreateRasterizerState(new RasterizerDescription
            {
                FillMode = FillMode.Solid,
                CullMode = CullMode.None,
                DepthClipEnable = false,
                ScissorEnable = false,
                MultisampleEnable = true,
                AntialiasedLineEnable = false
            });
            created.Push(rasterizerState);
            // The main projected pass deliberately keeps legacy geometry alive at the
            // camera plane. A shadow map cannot use that state: disabling depth clipping
            // lets casters behind the light or outside its near/far planes clamp into the
            // depth texture and can hide every useful floor shadow.
            shadowRasterizerState = device.CreateRasterizerState(new RasterizerDescription
            {
                FillMode = FillMode.Solid,
                CullMode = CullMode.None,
                DepthClipEnable = true,
                ScissorEnable = false,
                MultisampleEnable = false,
                AntialiasedLineEnable = false
            });
            created.Push(shadowRasterizerState);
            blendState = device.CreateBlendState(BlendDescription.AlphaBlend);
            created.Push(blendState);
            depthStencilState = device.CreateDepthStencilState(new DepthStencilDescription
            {
                DepthEnable = true,
                DepthWriteMask = DepthWriteMask.All,
                DepthFunc = ComparisonFunction.LessEqual,
                StencilEnable = false
            });
            created.Push(depthStencilState);
            int lightingBufferSize = Marshal.SizeOf<LightingConstants>();
            if (lightingBufferSize <= 0 || lightingBufferSize % 16 != 0)
            {
                throw new InvalidOperationException(
                    $"Lighting constant buffer size must be a positive multiple of 16, got {lightingBufferSize}.");
            }
            device.CreateBuffer(new BufferDescription
            {
                ByteWidth = (uint)lightingBufferSize,
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
                CPUAccessFlags = CpuAccessFlags.None
            }, null, out lightingBuffer).CheckError();
            if (lightingBuffer == null || lightingBuffer.NativePointer == 0)
            {
                throw new InvalidOperationException(
                    $"Direct3D returned no native lighting buffer for {lightingBufferSize} bytes.");
            }
            created.Push(lightingBuffer);
            int shadowConstantsBufferSize = Marshal.SizeOf<ShadowConstants>();
            if (shadowConstantsBufferSize <= 0 || shadowConstantsBufferSize % 16 != 0)
            {
                throw new InvalidOperationException(
                    $"Shadow constant buffer size must be a positive multiple of 16, got {shadowConstantsBufferSize}.");
            }
            device.CreateBuffer(new BufferDescription
            {
                ByteWidth = (uint)shadowConstantsBufferSize,
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ConstantBuffer,
                CPUAccessFlags = CpuAccessFlags.None
            }, null, out shadowConstantsBuffer).CheckError();
            if (shadowConstantsBuffer == null || shadowConstantsBuffer.NativePointer == 0)
                throw new InvalidOperationException("Direct3D returned no native shadow constant buffer.");
            created.Push(shadowConstantsBuffer);
            textureRegistry = new Direct3D11TextureRegistry(device);
            created.Push(textureRegistry);
            CreateBackBuffer();
        }
        catch
        {
            multisampleDepthStencilView?.Dispose();
            multisampleDepthBuffer?.Dispose();
            multisampleRenderTarget?.Dispose();
            multisampleColorBuffer?.Dispose();
            depthStencilView?.Dispose();
            depthBuffer?.Dispose();
            renderTarget?.Dispose();
            backBuffer?.Dispose();
            while (created.Count > 0)
                created.Pop().Dispose();
            throw;
        }
    }

    private static ReadOnlyMemory<byte> CompileEmbeddedShader(string entryPoint, string profile)
    {
        string source = LoadShaderSource(out string sourceName);
        return Compiler.Compile(source, entryPoint, sourceName, profile, ShaderFlags.EnableStrictness);
    }

    /// <summary>
    /// Prefers a shader file next to the executable so it can be edited and rerun without
    /// a rebuild, and falls back to the embedded copy so the renderer works with no setup.
    /// </summary>
    private static string LoadShaderSource(out string sourceName)
    {
        string shaderPath = Path.Combine(AppContext.BaseDirectory, "Shaders", "ProjectedTriangle.hlsl");
        if (File.Exists(shaderPath))
        {
            sourceName = shaderPath;
            return File.ReadAllText(shaderPath);
        }

        using Stream? stream = typeof(Direct3D11ProjectedTriangleRenderer).Assembly
            .GetManifestResourceStream(ShaderResourceName)
            ?? throw new InvalidOperationException(
                $"No shader found at '{shaderPath}' and the embedded fallback resource " +
                $"'{ShaderResourceName}' is missing from the renderer assembly.");
        using var reader = new StreamReader(stream);
        sourceName = ShaderResourceName;
        return reader.ReadToEnd();
    }

    public FeatureLevel FeatureLevel { get; }
    public Direct3D11TextureRegistry Textures => textureRegistry;
    public string? BackgroundTextureId { get; set; }
    public bool VerticalSync { get; set; } = true;
    public bool MultisampleAntialiasingEnabled { get; set; }
    public uint SupportedMultisampleCount => multisampleCount;
    public bool CapturePerformanceTimings { get; set; }
    public Direct3D11RenderTimings LastPerformanceTimings { get; private set; }
    public Direct3D11DepthOrderCounters GetDepthOrderCounters() => new(
        Interlocked.Read(ref depthSortCalls),
        Interlocked.Read(ref depthSortAscendingCalls),
        Interlocked.Read(ref depthSortDescendingCalls),
        Interlocked.Read(ref depthSortMixedCalls),
        Interlocked.Read(ref depthSortEqualOnlyCalls),
        Interlocked.Read(ref depthSortTriangleCount));

    public void SetDepthOrderCountersEnabled(bool enabled)
        => depthOrderCountersEnabled = enabled;

    public void ResetDepthOrderCounters()
    {
        Interlocked.Exchange(ref depthSortCalls, 0);
        Interlocked.Exchange(ref depthSortAscendingCalls, 0);
        Interlocked.Exchange(ref depthSortDescendingCalls, 0);
        Interlocked.Exchange(ref depthSortMixedCalls, 0);
        Interlocked.Exchange(ref depthSortEqualOnlyCalls, 0);
        Interlocked.Exchange(ref depthSortTriangleCount, 0);
    }
    public Color4 ClearColor { get; set; } = new(0.02f, 0.03f, 0.045f, 1f);
    public float ShadeNearZ { get; set; } = -1200f;
    public float ShadeFarZ { get; set; } = 1800f;
    public float MinimumShade { get; set; }

    /// <summary>
    /// When true (the default), triangles with a vertex behind the near plane are rejected
    /// because they cannot be perspective-corrected. Set to false to restore the legacy
    /// behavior of drawing them with a substituted W of 1, which places them at an
    /// approximate depth instead of removing them.
    /// </summary>
    public bool RejectTrianglesBehindNearPlane { get; set; } = true;

    public int GetRenderingTriangleCount() => renderingTriangleCount;

    public void SetLights(IReadOnlyList<RenderLight> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        lights.Clear();
        for (int index = 0; index < Math.Min(8, values.Count); index++)
        {
            values[index].Shadow?.Validate();
            lights.Add(values[index]);
        }
    }

    /// <summary>
    /// Triangles in the last frame that had a vertex behind the near plane. Depending on
    /// <see cref="RejectTrianglesBehindNearPlane"/> these were either rejected or drawn at
    /// an approximate depth. A non-zero value means geometry reached the camera plane.
    /// </summary>
    public int GetNearPlaneTriangleCount() => nearPlaneTriangleCount;

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (this.width == width && this.height == height)
            return;

        this.width = width;
        this.height = height;
        // Unless the caller pinned a fixed retro resolution via SetProjectionSize, the
        // projection space follows the swap chain so NDC mapping stays correct on resize.
        if (!hasExplicitProjectionSize)
        {
            projectionWidth = width;
            projectionHeight = height;
        }

        context.UnsetRenderTargets();
        multisampleDepthStencilView?.Dispose();
        multisampleDepthBuffer?.Dispose();
        multisampleRenderTarget?.Dispose();
        multisampleColorBuffer?.Dispose();
        depthStencilView?.Dispose();
        depthBuffer?.Dispose();
        renderTarget?.Dispose();
        backBuffer?.Dispose();
        multisampleDepthStencilView = null;
        multisampleDepthBuffer = null;
        multisampleRenderTarget = null;
        multisampleColorBuffer = null;
        depthStencilView = null;
        depthBuffer = null;
        renderTarget = null;
        backBuffer = null;
        swapChain.ResizeBuffers(SwapChainBufferCount, (uint)width, (uint)height, Format.B8G8R8A8_UNorm, SwapChainFlags.None).CheckError();
        CreateBackBuffer();
    }

    /// <summary>
    /// Pins the projection space used to map projected pixel coordinates into NDC.
    /// Once set, the projection size no longer follows <see cref="Resize"/>.
    /// </summary>
    public void SetProjectionSize(int width, int height)
    {
        projectionWidth = Math.Max(1, width);
        projectionHeight = Math.Max(1, height);
        hasExplicitProjectionSize = true;
    }

    public void RenderTriangles(List<ProjectedTriangleMesh> projectedTriangles)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(projectedTriangles);

        bool measure = CapturePerformanceTimings;
        long startTick = measure ? Stopwatch.GetTimestamp() : 0;

        // The depth buffer resolves opaque overlap per pixel, but the blend state is
        // alpha-blended, so translucent triangles must still be submitted back-to-front.
        if (depthOrderCountersEnabled)
        {
            ProjectedTriangleRenderMath.SortTrianglesByDepth(projectedTriangles, out DepthOrderKind order);
            Interlocked.Increment(ref depthSortCalls);
            Interlocked.Add(ref depthSortTriangleCount, projectedTriangles.Count);
            switch (order)
            {
                case DepthOrderKind.Ascending:
                    Interlocked.Increment(ref depthSortAscendingCalls);
                    break;
                case DepthOrderKind.Descending:
                    Interlocked.Increment(ref depthSortDescendingCalls);
                    break;
                case DepthOrderKind.Mixed:
                    Interlocked.Increment(ref depthSortMixedCalls);
                    break;
                case DepthOrderKind.Equal:
                    Interlocked.Increment(ref depthSortEqualOnlyCalls);
                    break;
            }
        }
        else
        {
            ProjectedTriangleRenderMath.SortTrianglesByDepth(projectedTriangles);
        }
        long sortTick = measure ? Stopwatch.GetTimestamp() : 0;
        BuildVerticesAndBatches(projectedTriangles);
        long buildTick = measure ? Stopwatch.GetTimestamp() : 0;
        renderingTriangleCount = vertices.Count / 3;
        bool bufferResized = vertices.Count > vertexCapacity;
        EnsureVertexBuffer(vertices.Count);
        EnsureShadowVertexBuffer(shadowVertices.Count);
        long bufferTick = measure ? Stopwatch.GetTimestamp() : 0;
        UploadVertices();
        UploadShadowVertices();
        UploadLights();
        RenderShadowMaps();
        long uploadTick = measure ? Stopwatch.GetTimestamp() : 0;

        bool useMultisampling = MultisampleAntialiasingEnabled
            && multisampleRenderTarget != null
            && multisampleDepthStencilView != null;
        ID3D11RenderTargetView activeRenderTarget = useMultisampling
            ? multisampleRenderTarget!
            : renderTarget!;
        ID3D11DepthStencilView activeDepthStencil = useMultisampling
            ? multisampleDepthStencilView!
            : depthStencilView!;

        context.OMSetRenderTargets(activeRenderTarget, activeDepthStencil);
        context.OMSetBlendState(blendState);
        context.OMSetDepthStencilState(depthStencilState);
        context.RSSetState(rasterizerState);
        SetAspectFitViewport();
        context.ClearRenderTargetView(activeRenderTarget, ClearColor);
        context.ClearDepthStencilView(activeDepthStencil, DepthStencilClearFlags.Depth, 1f, 0);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.IASetInputLayout(inputLayout);
        context.IASetVertexBuffer(0, vertexBuffer!, (uint)VertexStride);
        context.VSSetShader(vertexShader);
        context.PSSetShader(pixelShader);
        context.PSSetConstantBuffer(0, lightingBuffer);
        context.PSSetConstantBuffer(1, shadowConstantsBuffer);
        context.PSSetSampler(1, shadowSampler);
        BindShadowMapResources();
        long setupTick = measure ? Stopwatch.GetTimestamp() : 0;

        foreach (TriangleDrawBatch batch in batchBuilder.Batches)
        {
            context.PSSetShaderResource(0, textureRegistry.GetViewOrFallback(batch.TextureId));
            context.PSSetSampler(
                0,
                ResolveSampler(batch.TextureId));
            context.Draw((uint)batch.VertexCount, (uint)batch.StartVertex);
        }

        long drawTick = measure ? Stopwatch.GetTimestamp() : 0;

        if (useMultisampling)
        {
            context.UnsetRenderTargets();
            context.ResolveSubresource(
                backBuffer!,
                0,
                multisampleColorBuffer!,
                0,
                Format.B8G8R8A8_UNorm);
        }

        swapChain.Present(VerticalSync ? 1u : 0u, PresentFlags.None).CheckError();
        if (measure)
        {
            long presentTick = Stopwatch.GetTimestamp();
            double toMs = 1000d / Stopwatch.Frequency;
            LastPerformanceTimings = new Direct3D11RenderTimings(
                (sortTick - startTick) * toMs,
                (buildTick - sortTick) * toMs,
                (bufferTick - buildTick) * toMs,
                (uploadTick - bufferTick) * toMs,
                (setupTick - uploadTick) * toMs,
                (drawTick - setupTick) * toMs,
                (presentTick - drawTick) * toMs,
                renderingTriangleCount,
                batchBuilder.Batches.Count,
                vertices.Count * VertexStride,
                bufferResized);
        }
    }

    private void SetAspectFitViewport()
    {
        float scale = MathF.Min(
            width / (float)projectionWidth,
            height / (float)projectionHeight);
        float viewportWidth = projectionWidth * scale;
        float viewportHeight = projectionHeight * scale;
        float viewportX = (width - viewportWidth) * 0.5f;
        float viewportY = (height - viewportHeight) * 0.5f;
        context.RSSetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
    }

    private void BuildVerticesAndBatches(List<ProjectedTriangleMesh> triangles)
    {
        vertices.Clear();
        shadowVertices.Clear();
        batchBuilder.Reset();
        shadowBatchBuilder.Reset();
        nearPlaneTriangleCount = 0;

        if (textureRegistry.Contains(BackgroundTextureId))
        {
            const float backgroundRhw = 0.0001f;
            Vector4 white = Vector4.One;
            batchBuilder.AppendTriangle(BackgroundTextureId);
            vertices.Add(CreateVertex(0, 0, new TextureCoordinate(0, 0), backgroundRhw, white, 1f));
            vertices.Add(CreateVertex(projectionWidth, 0, new TextureCoordinate(1, 0), backgroundRhw, white, 1f));
            vertices.Add(CreateVertex(projectionWidth, projectionHeight, new TextureCoordinate(1, 1), backgroundRhw, white, 1f));
            batchBuilder.AppendTriangle(BackgroundTextureId);
            vertices.Add(CreateVertex(0, 0, new TextureCoordinate(0, 0), backgroundRhw, white, 1f));
            vertices.Add(CreateVertex(projectionWidth, projectionHeight, new TextureCoordinate(1, 1), backgroundRhw, white, 1f));
            vertices.Add(CreateVertex(0, projectionHeight, new TextureCoordinate(0, 1), backgroundRhw, white, 1f));
        }

        foreach (ProjectedTriangleMesh triangle in triangles)
        {
            // The projection pipeline emits rhw <= 0 for vertices behind the near plane,
            // which cannot be perspective-corrected. By default such triangles are rejected;
            // with RejectTrianglesBehindNearPlane disabled they are drawn with a substituted
            // W of 1, placing them at an approximate depth.
            if (!ProjectedTriangleRenderMath.IsRenderableReciprocalW(triangle.Rhw1) ||
                !ProjectedTriangleRenderMath.IsRenderableReciprocalW(triangle.Rhw2) ||
                !ProjectedTriangleRenderMath.IsRenderableReciprocalW(triangle.Rhw3))
            {
                nearPlaneTriangleCount++;
                if (RejectTrianglesBehindNearPlane)
                    continue;
            }

            string? resolvedTexture = textureRegistry.Contains(triangle.TextureId) ? triangle.TextureId : null;
            batchBuilder.AppendTriangle(resolvedTexture);

            Vector4 color = GetShadedColor(triangle);
            float useTexture = resolvedTexture == null ? 0f : 1f;
            float materialMode = (float)ResolveMaterialMode(triangle);
            Vector3 depthFadeColor = ParseRgb(triangle.DepthFadeColor);
            float depthFadeAmount = Math.Clamp(triangle.DepthFadeAmount, 0f, 1f);
            vertices.Add(CreateVertex(triangle.X1, triangle.Y1, triangle.Uv1, triangle.Rhw1, color, useTexture, triangle.ViewPosition1, triangle.ViewNormal1, materialMode, depthFadeColor, depthFadeAmount));
            vertices.Add(CreateVertex(triangle.X2, triangle.Y2, triangle.Uv2, triangle.Rhw2, color, useTexture, triangle.ViewPosition2, triangle.ViewNormal2, materialMode, depthFadeColor, depthFadeAmount));
            vertices.Add(CreateVertex(triangle.X3, triangle.Y3, triangle.Uv3, triangle.Rhw3, color, useTexture, triangle.ViewPosition3, triangle.ViewNormal3, materialMode, depthFadeColor, depthFadeAmount));

            if (ShouldCastShadow(triangle))
            {
                shadowBatchBuilder.AppendTriangle(resolvedTexture);
                shadowVertices.Add(CreateVertex(triangle.X1, triangle.Y1, triangle.Uv1, triangle.Rhw1, color, useTexture, triangle.ViewPosition1, triangle.ViewNormal1, materialMode));
                shadowVertices.Add(CreateVertex(triangle.X2, triangle.Y2, triangle.Uv2, triangle.Rhw2, color, useTexture, triangle.ViewPosition2, triangle.ViewNormal2, materialMode));
                shadowVertices.Add(CreateVertex(triangle.X3, triangle.Y3, triangle.Uv3, triangle.Rhw3, color, useTexture, triangle.ViewPosition3, triangle.ViewNormal3, materialMode));
            }
        }

        batchBuilder.Complete();
        shadowBatchBuilder.Complete();
    }

    private static bool ShouldCastShadow(ProjectedTriangleMesh triangle)
        => !triangle.UseEffectRenderingPipeline
           && !string.Equals(triangle.PartName, "Shadow", StringComparison.Ordinal)
           && !string.Equals(
               triangle.PartName,
               RenderPipelineMarkers.ParticleShadowPartName,
               StringComparison.Ordinal)
           && ProjectedTriangleRenderMath.ResolveOpacity(triangle.Opacity) >= 0.5f;

    private GpuVertex CreateVertex(int x, int y, TextureCoordinate uv, float rhw, Vector4 color, float useTexture, Vector3 viewPosition = default, Vector3 viewNormal = default, float materialMode = 0f, Vector3 depthFadeColor = default, float depthFadeAmount = 0f)
    {
        var (ndcX, ndcY) = ProjectedTriangleRenderMath.ScreenToNormalizedDevice(
            x, y, projectionWidth, projectionHeight);
        float safeRhw = ProjectedTriangleRenderMath.IsRenderableReciprocalW(rhw) ? rhw : 1f;
        return new GpuVertex(
            ndcX,
            ndcY,
            color,
            uv.U,
            uv.V,
            safeRhw,
            useTexture,
            viewPosition,
            viewNormal,
            materialMode,
            depthFadeColor,
            depthFadeAmount);
    }

    private static Vector3 ParseRgb(string? color)
    {
        string hex = color?.Trim().TrimStart('#') ?? string.Empty;
        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
            return Vector3.Zero;
        return new Vector3(
            ((rgb >> 16) & 255) / 255f,
            ((rgb >> 8) & 255) / 255f,
            (rgb & 255) / 255f);
    }

    private Vector4 GetShadedColor(ProjectedTriangleMesh triangle)
    {
        float alpha = ProjectedTriangleRenderMath.ResolveOpacity(triangle.Opacity);
        if (ResolveMaterialMode(triangle) == TriangleMaterialMode.Legacy)
        {
            float shadeKey = RenderShadeMath.GetTriangleShadeKey(
                triangle.CalculatedZ,
                triangle.TriangleAngle,
                ShadeNearZ,
                ShadeFarZ);
            shadeKey = Math.Max(Math.Clamp(MinimumShade, 0f, 1f), shadeKey);
            var (r, g, b) = RenderColorShading.GetShadeChannelsFromNormal(
                shadeKey,
                triangle.Color);
            return new Vector4(r / 255f, g / 255f, b / 255f, alpha);
        }

        string hex = triangle.Color.Trim().TrimStart('#');
        if (hex.Length != 6
            || !uint.TryParse(
                hex,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out uint rgb))
        {
            return new Vector4(0f, 1f, 1f, alpha);
        }

        return new Vector4(
            ((rgb >> 16) & 255) / 255f,
            ((rgb >> 8) & 255) / 255f,
            (rgb & 255) / 255f,
            alpha);
    }

    private static TriangleMaterialMode ResolveMaterialMode(ProjectedTriangleMesh triangle)
        => triangle.MaterialMode == TriangleMaterialMode.Legacy && triangle.IsLit
            ? TriangleMaterialMode.Lit
            : triangle.MaterialMode;

    private void UploadLights()
    {
        LightingConstants constants = default;
        constants.Header = new Vector4(lights.Count, 0, 0, 0);
        for (int index = 0; index < lights.Count; index++)
            constants.Set(index, ToGpuLight(lights[index]));

        context.UpdateSubresource(in constants, lightingBuffer, 0, 0, 0, null);
    }

    private static GpuLight ToGpuLight(RenderLight light)
        => new(
            new Vector4(light.ViewPosition, (float)light.Type),
            new Vector4(light.ViewDirection, light.Range),
            new Vector4(light.Color, light.Intensity),
            new Vector4(light.InnerConeCosine, light.OuterConeCosine, 0, 0));

    private void RenderShadowMaps()
    {
        IReadOnlyList<int> selectedIndices = RenderShadowLightSelection.Select(lights);
        if (shadowVertices.Count == 0)
            selectedIndices = [];

        for (int slotIndex = 0; slotIndex < shadowMapSlots.Length; slotIndex++)
        {
            context.PSSetShaderResource((uint)(slotIndex + 1), null!);
            if (slotIndex >= selectedIndices.Count)
                continue;

            int lightIndex = selectedIndices[slotIndex];
            RenderLight light = lights[lightIndex];
            RenderShadowSettings settings = light.Shadow!;
            ShadowMapSlot slot = EnsureShadowMapSlot(slotIndex, settings.MapSize);
            Matrix4x4 matrix = RenderShadowProjectionMath.CreateViewProjection(light);

            ShadowConstants passConstants = default;
            passConstants.Header = new Vector4(1, 0, 0, 0);
            passConstants.ViewProjection0 = matrix;
            context.UpdateSubresource(in passConstants, shadowConstantsBuffer, 0, 0, 0, null);

            context.OMSetRenderTargets((ID3D11RenderTargetView)null!, slot.DepthView);
            context.OMSetBlendState(null);
            context.OMSetDepthStencilState(depthStencilState);
            context.RSSetState(shadowRasterizerState);
            context.RSSetViewport(0, 0, settings.MapSize, settings.MapSize);
            context.ClearDepthStencilView(slot.DepthView, DepthStencilClearFlags.Depth, 1f, 0);
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            context.IASetInputLayout(inputLayout);
            context.IASetVertexBuffer(0, shadowVertexBuffer!, (uint)VertexStride);
            context.VSSetShader(shadowVertexShader);
            context.VSSetConstantBuffer(1, shadowConstantsBuffer);
            context.PSSetShader(shadowPixelShader);

            foreach (TriangleDrawBatch batch in shadowBatchBuilder.Batches)
            {
                context.PSSetShaderResource(0, textureRegistry.GetViewOrFallback(batch.TextureId));
                context.PSSetSampler(
                    0,
                    ResolveSampler(batch.TextureId));
                context.Draw((uint)batch.VertexCount, (uint)batch.StartVertex);
            }
        }

        ShadowConstants sceneConstants = default;
        sceneConstants.Header = new Vector4(selectedIndices.Count, 0, 0, 0);
        for (int slotIndex = 0; slotIndex < selectedIndices.Count; slotIndex++)
        {
            int lightIndex = selectedIndices[slotIndex];
            RenderLight light = lights[lightIndex];
            RenderShadowSettings settings = light.Shadow!;
            sceneConstants.Set(
                slotIndex,
                RenderShadowProjectionMath.CreateViewProjection(light),
                new Vector4(
                    lightIndex,
                    settings.DepthBias,
                    settings.NormalBias,
                    settings.Strength));
        }
        context.UpdateSubresource(in sceneConstants, shadowConstantsBuffer, 0, 0, 0, null);
    }

    private void BindShadowMapResources()
    {
        IReadOnlyList<int> selectedIndices = RenderShadowLightSelection.Select(lights);
        int count = shadowVertices.Count == 0 ? 0 : selectedIndices.Count;
        for (int slotIndex = 0; slotIndex < shadowMapSlots.Length; slotIndex++)
        {
            context.PSSetShaderResource(
                (uint)(slotIndex + 1),
                slotIndex < count ? shadowMapSlots[slotIndex]!.ResourceView : null!);
        }
    }

    private ShadowMapSlot EnsureShadowMapSlot(int slotIndex, int mapSize)
    {
        ShadowMapSlot? current = shadowMapSlots[slotIndex];
        if (current?.MapSize == mapSize)
            return current;

        current?.Dispose();
        ID3D11Texture2D texture = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)mapSize,
            Height = (uint)mapSize,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.R32_Typeless,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.DepthStencil | BindFlags.ShaderResource
        });
        ID3D11DepthStencilView depthView = device.CreateDepthStencilView(
            texture,
            new DepthStencilViewDescription
            {
                Format = Format.D32_Float,
                ViewDimension = DepthStencilViewDimension.Texture2D,
                Texture2D = new Texture2DDepthStencilView { MipSlice = 0 }
            });
        ID3D11ShaderResourceView resourceView = device.CreateShaderResourceView(
            texture,
            new ShaderResourceViewDescription
            {
                Format = Format.R32_Float,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Texture2D = new Texture2DShaderResourceView
                {
                    MostDetailedMip = 0,
                    MipLevels = 1
                }
            });
        var created = new ShadowMapSlot(mapSize, texture, depthView, resourceView);
        shadowMapSlots[slotIndex] = created;
        return created;
    }

    private void EnsureVertexBuffer(int requiredVertices)
    {
        if (requiredVertices <= vertexCapacity)
            return;

        vertexCapacity = Math.Max(requiredVertices, Math.Max(InitialTriangleCapacity * 3, vertexCapacity * 2));
        vertexBuffer?.Dispose();
        vertexBuffer = device.CreateBuffer(new BufferDescription
        {
            ByteWidth = (uint)(vertexCapacity * VertexStride),
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.VertexBuffer,
            CPUAccessFlags = CpuAccessFlags.Write
        });
    }

    private void EnsureShadowVertexBuffer(int requiredVertices)
    {
        if (requiredVertices <= shadowVertexCapacity)
            return;

        shadowVertexCapacity = Math.Max(
            requiredVertices,
            Math.Max(InitialTriangleCapacity * 3, shadowVertexCapacity * 2));
        shadowVertexBuffer?.Dispose();
        shadowVertexBuffer = device.CreateBuffer(new BufferDescription
        {
            ByteWidth = (uint)(shadowVertexCapacity * VertexStride),
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.VertexBuffer,
            CPUAccessFlags = CpuAccessFlags.Write
        });
    }

    private unsafe void UploadVertices()
    {
        if (vertices.Count == 0)
            return;
        MappedSubresource mapped = context.Map(vertexBuffer!, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        ReadOnlySpan<GpuVertex> source = CollectionsMarshal.AsSpan(vertices);
        fixed (GpuVertex* sourcePointer = source)
        {
            long bytes = source.Length * sizeof(GpuVertex);
            Buffer.MemoryCopy(sourcePointer, (void*)mapped.DataPointer, bytes, bytes);
        }
        context.Unmap(vertexBuffer!, 0);
    }

    private unsafe void UploadShadowVertices()
    {
        if (shadowVertices.Count == 0)
            return;
        MappedSubresource mapped = context.Map(
            shadowVertexBuffer!,
            0,
            MapMode.WriteDiscard,
            Vortice.Direct3D11.MapFlags.None);
        ReadOnlySpan<GpuVertex> source = CollectionsMarshal.AsSpan(shadowVertices);
        fixed (GpuVertex* sourcePointer = source)
        {
            long bytes = source.Length * sizeof(GpuVertex);
            Buffer.MemoryCopy(sourcePointer, (void*)mapped.DataPointer, bytes, bytes);
        }
        context.Unmap(shadowVertexBuffer!, 0);
    }

    private void CreateBackBuffer()
    {
        backBuffer = swapChain.GetBuffer<ID3D11Texture2D>(0);
        renderTarget = device.CreateRenderTargetView(backBuffer);
        depthBuffer = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.D32_Float,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.DepthStencil
        });
        depthStencilView = device.CreateDepthStencilView(depthBuffer);

        if (multisampleCount <= 1)
            return;

        var multisampleDescription = new SampleDescription(multisampleCount, 0);
        multisampleColorBuffer = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = multisampleDescription,
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget
        });
        multisampleRenderTarget = device.CreateRenderTargetView(multisampleColorBuffer);
        multisampleDepthBuffer = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.D32_Float,
            SampleDescription = multisampleDescription,
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.DepthStencil
        });
        multisampleDepthStencilView = device.CreateDepthStencilView(multisampleDepthBuffer);
    }

    private ID3D11SamplerState ResolveSampler(string? textureId)
        => textureRegistry.GetSampling(textureId) switch
        {
            TextureSamplingMode.Anisotropic => anisotropicSampler,
            TextureSamplingMode.Linear => linearSampler,
            _ => pointSampler
        };

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        context.ClearState();
        ((IDisposable)textureRegistry).Dispose();
        foreach (ShadowMapSlot? slot in shadowMapSlots)
            slot?.Dispose();
        shadowVertexBuffer?.Dispose();
        vertexBuffer?.Dispose();
        shadowConstantsBuffer.Dispose();
        lightingBuffer.Dispose();
        depthStencilState.Dispose();
        blendState.Dispose();
        shadowRasterizerState.Dispose();
        rasterizerState.Dispose();
        anisotropicSampler.Dispose();
        linearSampler.Dispose();
        pointSampler.Dispose();
        shadowSampler.Dispose();
        inputLayout.Dispose();
        shadowPixelShader.Dispose();
        shadowVertexShader.Dispose();
        pixelShader.Dispose();
        vertexShader.Dispose();
        multisampleDepthStencilView?.Dispose();
        multisampleDepthBuffer?.Dispose();
        multisampleRenderTarget?.Dispose();
        multisampleColorBuffer?.Dispose();
        depthStencilView?.Dispose();
        depthBuffer?.Dispose();
        renderTarget?.Dispose();
        backBuffer?.Dispose();
        swapChain.Dispose();
        context.Dispose();
        device.Dispose();
        factory.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct GpuVertex(
        float X,
        float Y,
        Vector4 Color,
        float U,
        float V,
        float Rhw,
        float UseTexture,
        Vector3 ViewPosition,
        Vector3 ViewNormal,
        float MaterialMode,
        Vector3 DepthFadeColor,
        float DepthFadeAmount);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct GpuLight(
        Vector4 PositionAndType,
        Vector4 DirectionAndRange,
        Vector4 ColorAndIntensity,
        Vector4 ConeCosines);

    [StructLayout(LayoutKind.Sequential)]
    private struct LightingConstants
    {
        public Vector4 Header;
        public GpuLight Light0;
        public GpuLight Light1;
        public GpuLight Light2;
        public GpuLight Light3;
        public GpuLight Light4;
        public GpuLight Light5;
        public GpuLight Light6;
        public GpuLight Light7;

        public void Set(int index, GpuLight value)
        {
            switch (index)
            {
                case 0: Light0 = value; break;
                case 1: Light1 = value; break;
                case 2: Light2 = value; break;
                case 3: Light3 = value; break;
                case 4: Light4 = value; break;
                case 5: Light5 = value; break;
                case 6: Light6 = value; break;
                case 7: Light7 = value; break;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShadowConstants
    {
        public Vector4 Header;
        public Matrix4x4 ViewProjection0;
        public Matrix4x4 ViewProjection1;
        public Vector4 Parameters0;
        public Vector4 Parameters1;

        public void Set(int slot, Matrix4x4 matrix, Vector4 parameters)
        {
            if (slot == 0)
            {
                ViewProjection0 = matrix;
                Parameters0 = parameters;
            }
            else if (slot == 1)
            {
                ViewProjection1 = matrix;
                Parameters1 = parameters;
            }
        }
    }

    private sealed class ShadowMapSlot(
        int mapSize,
        ID3D11Texture2D texture,
        ID3D11DepthStencilView depthView,
        ID3D11ShaderResourceView resourceView) : IDisposable
    {
        public int MapSize { get; } = mapSize;
        public ID3D11DepthStencilView DepthView { get; } = depthView;
        public ID3D11ShaderResourceView ResourceView { get; } = resourceView;

        public void Dispose()
        {
            ResourceView.Dispose();
            DepthView.Dispose();
            texture.Dispose();
        }
    }
}
