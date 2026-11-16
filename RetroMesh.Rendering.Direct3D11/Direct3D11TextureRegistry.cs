using Vortice.Direct3D11;
using Vortice.DXGI;
using System.Runtime.InteropServices;

namespace RetroMesh.Rendering.Direct3D11;

public enum TextureSamplingMode
{
    Point,
    Linear,
    Anisotropic
}

/// <summary>
/// Registry of GPU textures owned by <see cref="Direct3D11ProjectedTriangleRenderer"/>.
/// The renderer owns the lifetime of every registered texture and disposes them, so
/// <see cref="IDisposable.Dispose"/> is implemented explicitly and is not part of the
/// normal surface area. Consumers should only call <see cref="RegisterBgra32"/>.
/// </summary>
public sealed class Direct3D11TextureRegistry : IDisposable
{
    private readonly ID3D11Device device;
    private readonly Dictionary<string, TextureResource> textures = new(StringComparer.Ordinal);
    private readonly TextureResource fallbackTexture;

    internal Direct3D11TextureRegistry(ID3D11Device device)
    {
        this.device = device;
        fallbackTexture = CreateTexture(1, 1, [255, 255, 255, 255]);
    }

    public void RegisterBgra32(
        string textureId,
        int width,
        int height,
        ReadOnlySpan<byte> pixels,
        TextureSamplingMode sampling = TextureSamplingMode.Point)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(textureId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (pixels.Length != checked(width * height * 4))
            throw new ArgumentException("BGRA32 pixel data must contain exactly width * height * 4 bytes.", nameof(pixels));

        TextureResource resource = CreateTexture(width, height, pixels, sampling);

        if (textures.Remove(textureId, out TextureResource? previous))
            previous.Dispose();
        textures.Add(textureId, resource);
    }

    /// <summary>
    /// Returns whether a texture is registered under <paramref name="textureId"/>.
    /// </summary>
    internal bool Contains(string? textureId)
        => textureId != null && textures.ContainsKey(textureId);

    /// <summary>
    /// Returns the view registered under <paramref name="textureId"/>, or the opaque
    /// white 1x1 fallback view when the id is null or unregistered. Never returns null,
    /// so an unregistered id renders as untextured vertex color rather than failing.
    /// </summary>
    internal ID3D11ShaderResourceView GetViewOrFallback(string? textureId)
    {
        if (textureId != null && textures.TryGetValue(textureId, out TextureResource? resource))
            return resource.View;

        return fallbackTexture.View;
    }

    internal TextureSamplingMode GetSampling(string? textureId)
        => textureId != null && textures.TryGetValue(textureId, out TextureResource? resource)
            ? resource.Sampling
            : TextureSamplingMode.Point;

    private unsafe TextureResource CreateTexture(
        int width,
        int height,
        ReadOnlySpan<byte> pixels,
        TextureSamplingMode sampling = TextureSamplingMode.Point)
    {
        if (sampling != TextureSamplingMode.Anisotropic)
        {
            fixed (byte* data = pixels)
            {
                return CreateImmutableTexture(width, height, 1,
                    [new SubresourceData(data, (uint)(width * 4))], sampling);
            }
        }

        List<MipLevel> levels = BuildMipChain(width, height, pixels);
        var handles = new GCHandle[levels.Count];
        try
        {
            var initialData = new SubresourceData[levels.Count];
            for (int index = 0; index < levels.Count; index++)
            {
                handles[index] = GCHandle.Alloc(levels[index].Pixels, GCHandleType.Pinned);
                initialData[index] = new SubresourceData(
                    handles[index].AddrOfPinnedObject().ToPointer(),
                    (uint)(levels[index].Width * 4));
            }
            return CreateImmutableTexture(width, height, levels.Count, initialData, sampling);
        }
        finally
        {
            foreach (GCHandle handle in handles)
                if (handle.IsAllocated)
                    handle.Free();
        }
    }

    private TextureResource CreateImmutableTexture(int width, int height, int mipLevels,
        SubresourceData[] initialData, TextureSamplingMode sampling)
    {
        ID3D11Texture2D texture = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = (uint)mipLevels,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Immutable,
            BindFlags = BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None
        }, initialData);
        return new TextureResource(texture, device.CreateShaderResourceView(texture), sampling);
    }

    private static List<MipLevel> BuildMipChain(int width, int height, ReadOnlySpan<byte> source)
    {
        var levels = new List<MipLevel>();
        byte[] current = source.ToArray();
        int currentWidth = width;
        int currentHeight = height;
        levels.Add(new MipLevel(currentWidth, currentHeight, current));
        while (currentWidth > 1 || currentHeight > 1)
        {
            int nextWidth = Math.Max(1, currentWidth / 2);
            int nextHeight = Math.Max(1, currentHeight / 2);
            var next = new byte[nextWidth * nextHeight * 4];
            for (int y = 0; y < nextHeight; y++)
            for (int x = 0; x < nextWidth; x++)
            for (int channel = 0; channel < 4; channel++)
            {
                int sum = 0;
                for (int oy = 0; oy < 2; oy++)
                for (int ox = 0; ox < 2; ox++)
                {
                    int sx = Math.Min(currentWidth - 1, x * 2 + ox);
                    int sy = Math.Min(currentHeight - 1, y * 2 + oy);
                    sum += current[(sy * currentWidth + sx) * 4 + channel];
                }
                next[(y * nextWidth + x) * 4 + channel] = (byte)(sum / 4);
            }
            current = next;
            currentWidth = nextWidth;
            currentHeight = nextHeight;
            levels.Add(new MipLevel(currentWidth, currentHeight, current));
        }
        return levels;
    }

    void IDisposable.Dispose()
    {
        foreach (TextureResource texture in textures.Values)
            texture.Dispose();
        textures.Clear();
        fallbackTexture.Dispose();
    }

    private sealed class TextureResource(
        ID3D11Texture2D texture,
        ID3D11ShaderResourceView view,
        TextureSamplingMode sampling) : IDisposable
    {
        public ID3D11ShaderResourceView View { get; } = view;
        public TextureSamplingMode Sampling { get; } = sampling;

        public void Dispose()
        {
            View.Dispose();
            texture.Dispose();
        }
    }

    private sealed record MipLevel(int Width, int Height, byte[] Pixels);
}
