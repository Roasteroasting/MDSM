using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Worlds;

namespace MDSM.Rendering;

// GPU resources belong to the renderer, keeping storage and generation graphics-independent.
internal sealed class ChunkMesh : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly Chunk _chunk;
    private readonly MDSM.Worlds.Streaming.SectionCoord? _sectionCoord;
    private readonly Microsoft.Xna.Framework.BoundingBox _sectionBounds;
    private DynamicVertexBuffer _vertices, _text, _translucent;
    private int _revision = -1;
    private int _vertexCount, _textCount, _translucentCount, _shadowVertexCount;
    private TextureBatch[] _batches = Array.Empty<TextureBatch>();
    private TextureBatch[] _shadowBatches = Array.Empty<TextureBatch>();

    // Main-thread reusable upload scratch buffers (zero per-upload dictionary/list churn).
    private static VertexPositionColorTexture[] _partitionScratch = Array.Empty<VertexPositionColorTexture>();
    private static List<VertexPositionColorTexture>[] _shadowPageLists = Array.Empty<List<VertexPositionColorTexture>>();
    private static List<VertexPositionColorTexture>[] _nonShadowPageLists = Array.Empty<List<VertexPositionColorTexture>>();
    private static readonly List<TextureBatch> _allBatchScratch = new(8);
    private static readonly List<TextureBatch> _shadowBatchScratch = new(8);

    public Microsoft.Xna.Framework.BoundingBox Bounds => _chunk != null ? _chunk.Bounds : _sectionBounds;
    public bool HasGeometry => _vertexCount > 0 || _textCount > 0 || _translucentCount > 0;
    internal bool HasShadowGeometry => _shadowVertexCount > 0;
    internal bool HasText => _textCount > 0;
    internal bool HasTranslucent => _translucentCount > 0;
    internal Chunk Chunk => _chunk;
    internal MDSM.Worlds.Streaming.SectionCoord? SectionCoord => _sectionCoord;
    internal long OriginX => _chunk != null ? _chunk.OriginX : _sectionCoord.Value.BlockX;
    internal long OriginZ => _chunk != null ? _chunk.OriginZ : _sectionCoord.Value.BlockZ;
    internal Microsoft.Xna.Framework.BoundingBox RelativeBounds(long originX, long originZ)
    {
        if (_chunk != null)
        {
            var p = new Microsoft.Xna.Framework.Vector3(_chunk.OriginX - originX, 0, _chunk.OriginZ - originZ);
            return new(p, p + new Microsoft.Xna.Framework.Vector3(16, 128, 16));
        }
        var sc = _sectionCoord.Value;
        var sp = new Microsoft.Xna.Framework.Vector3(sc.BlockX - originX, sc.BlockY, sc.BlockZ - originZ);
        return new(sp, sp + new Microsoft.Xna.Framework.Vector3(16, 16, 16));
    }
    internal int UploadedRevision => _revision;
    internal bool NeedsBuild => _chunk != null && _revision != _chunk.Revision;
    internal bool SmoothLighting { get; private set; }
    internal bool FancyGraphics { get; private set; } = true;
    internal SeasonProfile FoliageProfile { get; private set; } = SeasonProfile.Summer;
    internal ReadOnlySpan<TextureBatch> Batches => _batches;
    internal ReadOnlySpan<TextureBatch> ShadowBatches => _shadowBatches;
    internal void Invalidate() => _revision = -1;
    internal int VertexCount => _vertexCount + _textCount + _translucentCount;
    internal long BufferBytes => ((long)(_vertices?.VertexCount ?? 0) + (_text?.VertexCount ?? 0) + (_translucent?.VertexCount ?? 0)) * VertexPositionColorTexture.VertexDeclaration.VertexStride;
    internal static long LiveBufferBytes { get; private set; }
    internal static int LiveBuffers { get; private set; }

    public ChunkMesh(GraphicsDevice device, Chunk chunk)
    {
        _device = device;
        _chunk = chunk;
    }

    public ChunkMesh(GraphicsDevice device, MDSM.Worlds.Streaming.SectionCoord coord, Microsoft.Xna.Framework.BoundingBox bounds)
    {
        _device = device;
        _sectionCoord = coord;
        _sectionBounds = bounds;
    }

    public bool Update(World world, ChunkMeshBuilder builder)
    {
        if (_revision == _chunk.Revision && SmoothLighting == builder.SmoothLighting && FancyGraphics == builder.FancyGraphics && FoliageProfile == builder.FoliageProfile)
            return false;

        builder.Build(world, _chunk);
        UploadPrepared(builder, _chunk.Revision);
        return true;
    }

    internal void UploadPrepared(ChunkMeshBuilder builder, int revision)
    {
        SmoothLighting = builder.SmoothLighting;
        FancyGraphics = builder.FancyGraphics;
        FoliageProfile = builder.FoliageProfile;
        _vertexCount = builder.VertexCount;
        _textCount = builder.TextVertexCount;
        VertexPositionColorTexture[] uploadVertices;
        if (!builder.HasMultiPageTextures && !builder.HasNonShadowGeometry)
        {
            if (_batches.Length != 1) _batches = new TextureBatch[1];
            _batches[0] = new TextureBatch(0, 0, _vertexCount);
            _shadowVertexCount = _vertexCount;
            _shadowBatches = _vertexCount > 0 ? _batches : Array.Empty<TextureBatch>();
            uploadVertices = builder.Vertices;
        }
        else if (!builder.HasMultiPageTextures)
        {
            if (_partitionScratch.Length < _vertexCount) _partitionScratch = new VertexPositionColorTexture[Math.Max(_vertexCount, 4096)];
            var src = builder.Vertices;
            var noShadow = builder.NoShadow;
            int shadowCount = 0;
            for (int i = 0; i < _vertexCount; i += 3)
                if (!noShadow[i]) shadowCount += 3;
            int sOut = 0, nOut = shadowCount;
            for (int i = 0; i < _vertexCount; i += 3)
            {
                if (!noShadow[i]) { _partitionScratch[sOut++] = src[i]; _partitionScratch[sOut++] = src[i + 1]; _partitionScratch[sOut++] = src[i + 2]; }
                else { _partitionScratch[nOut++] = src[i]; _partitionScratch[nOut++] = src[i + 1]; _partitionScratch[nOut++] = src[i + 2]; }
            }
            if (_batches.Length != 1) _batches = new TextureBatch[1];
            _batches[0] = new TextureBatch(0, 0, _vertexCount);
            _shadowVertexCount = shadowCount;
            if (shadowCount == 0) _shadowBatches = Array.Empty<TextureBatch>();
            else
            {
                if (_shadowBatches.Length != 1) _shadowBatches = new TextureBatch[1];
                _shadowBatches[0] = new TextureBatch(0, 0, shadowCount);
            }
            uploadVertices = _partitionScratch;
        }
        else
        {
            var src = builder.Vertices;
            var pages = builder.TexturePages;
            var noShadow = builder.NoShadow;
            int maxPage = 0;
            for (int i = 0; i < _vertexCount; i += 3)
                if (pages[i] > maxPage) maxPage = pages[i];

            if (_shadowPageLists.Length <= maxPage)
            {
                int newLen = Math.Max(maxPage + 1, 4);
                Array.Resize(ref _shadowPageLists, newLen);
                Array.Resize(ref _nonShadowPageLists, newLen);
            }

            for (int i = 0; i < _vertexCount; i += 3)
            {
                int page = pages[i];
                var buckets = noShadow[i] ? _nonShadowPageLists : _shadowPageLists;
                var list = buckets[page] ??= new List<VertexPositionColorTexture>(256);
                list.Add(src[i]);
                list.Add(src[i + 1]);
                list.Add(src[i + 2]);
            }

            if (_partitionScratch.Length < _vertexCount) _partitionScratch = new VertexPositionColorTexture[Math.Max(_vertexCount, 4096)];
            _allBatchScratch.Clear();
            _shadowBatchScratch.Clear();
            int start = 0;
            for (int p = 0; p <= maxPage; p++)
            {
                var list = _shadowPageLists[p];
                if (list == null || list.Count == 0) continue;
                list.CopyTo(_partitionScratch, start);
                var batch = new TextureBatch(p, start, list.Count);
                _shadowBatchScratch.Add(batch);
                _allBatchScratch.Add(batch);
                start += list.Count;
                list.Clear();
            }
            _shadowVertexCount = start;
            for (int p = 0; p <= maxPage; p++)
            {
                var list = _nonShadowPageLists[p];
                if (list == null || list.Count == 0) continue;
                list.CopyTo(_partitionScratch, start);
                _allBatchScratch.Add(new TextureBatch(p, start, list.Count));
                start += list.Count;
                list.Clear();
            }
            CopyBatches(ref _batches, _allBatchScratch);
            CopyBatches(ref _shadowBatches, _shadowBatchScratch);
            uploadVertices = _partitionScratch;
        }
        Upload(ref _vertices, uploadVertices, _vertexCount, 1024);
        Upload(ref _text, builder.TextVertices, _textCount, 96);
        _translucentCount = builder.TranslucentVertexCount;
        Upload(ref _translucent, builder.TranslucentVertices, _translucentCount, 256);
        _revision = revision;
    }

    private static void CopyBatches(ref TextureBatch[] target, List<TextureBatch> source)
    {
        if (source.Count == 0) { target = Array.Empty<TextureBatch>(); return; }
        if (target.Length != source.Count) target = new TextureBatch[source.Count];
        source.CopyTo(target);
    }

    private void Upload(ref DynamicVertexBuffer buffer, VertexPositionColorTexture[] data, int count, int step)
    {
        if (count > 0)
        {
            if (buffer == null || buffer.VertexCount < count || buffer.VertexCount > Math.Max(step * 4, count * 2))
            {
                // Leave room for edits instead of reallocating after every added face.
                // A modest edit margin avoids the up-to-100% waste of power-of-two capacities.
                int capacity = (count + step - 1) / step * step;
                ReleaseBuffer(ref buffer);
                buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
                LiveBufferBytes += (long)capacity * VertexPositionColorTexture.VertexDeclaration.VertexStride;
                LiveBuffers++;
            }
            buffer.SetData(data, 0, count, SetDataOptions.Discard);
        }
        else ReleaseBuffer(ref buffer);
    }

    internal bool SinglePageZero => _batches.Length == 1 && _batches[0].Page == 0;
    internal bool ShadowSinglePageZero => _shadowBatches.Length == 1 && _shadowBatches[0].Page == 0;

    internal void BindVertexBuffer()
    {
        if (_vertexCount > 0) _device.SetVertexBuffer(_vertices);
    }

    internal void DrawSinglePage0()
    {
        if (_vertexCount == 0) return;
        _device.SetVertexBuffer(_vertices);
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _vertexCount / 3);
    }

    internal void DrawShadowSinglePage0()
    {
        if (_shadowVertexCount == 0) return;
        _device.SetVertexBuffer(_vertices);
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _shadowVertexCount / 3);
    }

    public void Draw(Action<int> bindPage = null)
    {
        if (_vertexCount == 0) return;
        _device.SetVertexBuffer(_vertices);
        foreach (var batch in _batches) { bindPage?.Invoke(batch.Page); _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3); }
    }

    internal void DrawShadow(Action<int> bindPage = null)
    {
        if (_shadowVertexCount == 0) return;
        _device.SetVertexBuffer(_vertices);
        foreach (var batch in _shadowBatches) { bindPage?.Invoke(batch.Page); _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3); }
    }

    internal void DrawText()
    {
        if (_textCount == 0) return;
        _device.SetVertexBuffer(_text);
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _textCount / 3);
    }

    internal void DrawTranslucent()
    {
        if (_translucentCount == 0) return;
        _device.SetVertexBuffer(_translucent);
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _translucentCount / 3);
    }

    private static void ReleaseBuffer(ref DynamicVertexBuffer buffer)
    {
        if (buffer == null) return;
        LiveBufferBytes -= (long)buffer.VertexCount * VertexPositionColorTexture.VertexDeclaration.VertexStride;
        LiveBuffers--;
        buffer.Dispose();
        buffer = null;
    }

    public void Dispose()
    {
        ReleaseBuffer(ref _vertices);
        ReleaseBuffer(ref _text);
        ReleaseBuffer(ref _translucent);
        _vertexCount = _textCount = _translucentCount = _shadowVertexCount = 0;
        _revision = -1;
        _batches = Array.Empty<TextureBatch>();
        _shadowBatches = Array.Empty<TextureBatch>();
    }
}
