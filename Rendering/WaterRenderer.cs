using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Separate transparent pass after opaque terrain/entities, before view models and UI.
internal sealed class WaterRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly World _world;
    private readonly Effect _effect;
    public float Brightness { get; set; }=.5f;
    public bool EnhancedWater { get; set; }
    public bool RainAtmosphere { get; set; } = true;
    public float EmissiveBoost { get; set; }
    public float PsxVertexSnap { get; set; }
    private const double RipplePhasePeriod = 20.0 * Math.PI;
    private static float PositiveMod(long value, double period)
    {
        double m = value % period;
        if (m < 0) m += period;
        return (float)m;
    }
    private List<WaterFace>[] _chunks;
    private int[] _revisions;
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private List<int> _visible = new(), _nextVisible = new();
    private WaterSortKey[] _order = new WaterSortKey[1024];
    private WaterFace[] _faces = new WaterFace[1024];
    private VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[6144];
    private DynamicVertexBuffer _buffer;
    private Vector3 _lastPosition;
    private Matrix _lastViewProjection;
    private int _count;
    private bool _initialized;
    private readonly Texture2D _texture;
    private readonly ChunkRegion _region;
    private readonly bool _ownsRegion;
    private int _regionVersion = -1;
    private bool _geometryChanged;
    internal int CachedChunks { get; private set; }
    internal int CachedFaces { get; private set; }
    internal long BufferBytes => (long)(_buffer?.VertexCount ?? 0) * VertexPositionColorTexture.VertexDeclaration.VertexStride;
    internal int DrawnVertices => _count * 6;
    internal bool NeedsBuild(int index) => _revisions[index] != _world.ChunkAtSlot(index).WaterRevision;
    internal void Evict(int index)
    {
        if (_chunks[index] != null)
        {
            CachedChunks--;
            CachedFaces -= _chunks[index].Count;
            _geometryChanged |= _chunks[index].Count>0;
        }
        _chunks[index] = null; _revisions[index] = -1;
    }
    internal void PrepareChunk(int index)
    {
        if (!NeedsBuild(index)) return;
        Chunk chunk = _world.ChunkAtSlot(index); _revisions[index] = chunk.WaterRevision;
        if (chunk.WaterCount == 0&&!_world.Industry.HasRim(chunk)) { Evict(index); _revisions[index] = chunk.WaterRevision; return; }
        if (_chunks[index] == null) { _chunks[index] = new List<WaterFace>(); CachedChunks++; }
        CachedFaces -= _chunks[index].Count;
        WaterMeshBuilder.Build(_world, chunk, _chunks[index]);
        CachedFaces += _chunks[index].Count; _geometryChanged = true;
    }

    public WaterRenderer(GraphicsDevice device, TextureAtlas atlas, World world, ChunkRegion region = null)
    {
        _device = device; _world = world; _texture = atlas.Water;
        _ownsRegion = region == null; _region = region ?? new ChunkRegion(world);
        _chunks = new List<WaterFace>[world.ChunkSlotCapacity]; _revisions = new int[world.ChunkSlotCapacity];
        Array.Fill(_revisions, -1);
        _effect = atlas.WaterEffect.Clone();
    }

    internal void EnsureSlotCapacity(int capacity)
    {
        if (capacity <= _chunks.Length) return;
        int oldLength = _chunks.Length;
        Array.Resize(ref _chunks, capacity);
        Array.Resize(ref _revisions, capacity);
        Array.Fill(_revisions, -1, oldLength, capacity - oldLength);
    }
    internal void UploadPrepared(int slot,List<WaterFace> faces,int revision)
    {
        EnsureSlotCapacity(Math.Max(_world.ChunkSlotCapacity, slot + 1));
        Evict(slot);
        _revisions[slot]=revision;
        if (faces.Count==0) return;
        _chunks[slot]=faces;
        CachedChunks++;
        CachedFaces+=faces.Count;
        _geometryChanged=true;
    }
    private long _originX=long.MinValue,_originZ;
    public void Draw(Camera camera)
    {
        EnsureSlotCapacity(_world.ChunkSlotCapacity);
        Matrix projection = camera.Projection(_device.Viewport.AspectRatio), viewProjection = camera.View * projection;
        if (_ownsRegion)
        {
            if (_region.Update(camera.Position, _device.Viewport.AspectRatio, camera.ViewFarPlane, camera.FieldOfView)) foreach (int index in _region.Removed) Evict(index);
            // Standalone water checks use the same bounded region. Gameplay shares terrain's upload budget.
            foreach (int index in _region.Indices) PrepareChunk(index);
        }
        if(_originX!=_world.OriginX||_originZ!=_world.OriginZ){_geometryChanged=true;_originX=_world.OriginX;_originZ=_world.OriginZ;}
        bool changed = !_initialized || _geometryChanged || _regionVersion != _region.Version
            || camera.Position != _lastPosition || viewProjection != _lastViewProjection;
        if (changed)
        {
            bool faceSetChanged = !_initialized || _geometryChanged || _regionVersion != _region.Version;
            bool upload = faceSetChanged || camera.Position != _lastPosition;
            _frustum.Matrix = viewProjection; _nextVisible.Clear();
            foreach (int i in _region.Indices)
            {
                if (_chunks[i] == null || _chunks[i].Count == 0 || !_frustum.Intersects(_world.RelativeBounds(_world.ChunkAtSlot(i)))) continue;
                int index = _nextVisible.Count;
                if (index >= _visible.Count || _visible[index] != i) faceSetChanged = upload = true;
                _nextVisible.Add(i);
            }
            if (_nextVisible.Count != _visible.Count) faceSetChanged = upload = true;
            // Rotation does not change distance ordering. Reuse the GPU batch while the
            // visible chunk set, camera position and geometry are unchanged.
            if (upload)
            {
                if (faceSetChanged)
                {
                    _count = 0;
                    foreach (int index in _nextVisible)
                    {
                        Vector3 offset = _world.IsInfinite ? new Vector3(_world.ChunkAtSlot(index).OriginX - _world.OriginX, 0, _world.ChunkAtSlot(index).OriginZ - _world.OriginZ) : Vector3.Zero;
                        foreach (WaterFace face in _chunks[index])
                        {
                            if (_count == _faces.Length) Array.Resize(ref _faces, _faces.Length * 2);
                            _faces[_count++] = face with { A = face.A + offset, B = face.B + offset, C = face.C + offset, D = face.D + offset };
                        }
                    }
                }
                // Sort compact keys, computing each distance once rather than comparing and
                // repeatedly copying 52-byte faces/averaging four corners during every comparison.
                if (_order.Length < _count) Array.Resize(ref _order, _faces.Length);
                for (int i = 0; i < _count; i++)
                {
                    int index = faceSetChanged ? i : _order[i].Index;
                    _order[i] = new WaterSortKey(index, Vector3.DistanceSquared(_faces[index].Center, camera.Position));
                }
                if (faceSetChanged) Array.Sort(_order, 0, _count);
                else UpdateOrder(_order, _count);
                if (_vertices.Length < _count * 6) Array.Resize(ref _vertices, Math.Max(_vertices.Length * 2, _count * 6));
                for (int i = 0; i < _count; i++) _faces[_order[i].Index].CopyTo(_vertices, i * 6);
                if (_count > 0)
                {
                    if (_buffer == null || _buffer.VertexCount < _count * 6)
                    {
                        _buffer?.Dispose(); _buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), _vertices.Length, BufferUsage.WriteOnly);
                    }
                    _buffer.SetData(_vertices, 0, _count * 6, SetDataOptions.Discard);
                }
            }
            (_visible, _nextVisible) = (_nextVisible, _visible);
            _initialized = true; _geometryChanged = false; _regionVersion = _region.Version;
            _lastPosition = camera.Position; _lastViewProjection = viewProjection;
        }
        if (_count == 0) return;
        BlendState blend = _device.BlendState; DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState; SamplerState sampler = _device.SamplerStates[0]; Texture texture = _device.Textures[0];
        try
        {
            _device.BlendState = BlendState.NonPremultiplied;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            _device.RasterizerState = RasterizerState.CullNone;
            _device.SamplerStates[0] = EnhancedWater ? SamplerState.PointWrap : SamplerState.PointClamp;
            _device.Textures[0] = _texture;
            var atmo = WorldAtmosphere.Evaluate(_world.Time, RainAtmosphere);
            bool useAtmo = !camera.Underwater && !camera.InLava;
            _effect.Parameters["ViewProjection"].SetValue(viewProjection);
            _effect.Parameters["CameraPosition"].SetValue(camera.Position);
            _effect.Parameters["WorldOriginOffset"].SetValue(new Vector2(PositiveMod(_world.OriginX, RipplePhasePeriod), PositiveMod(_world.OriginZ, RipplePhasePeriod)));
            _effect.Parameters["TimeSeconds"].SetValue((float)_world.Weather.MotionSeconds);
            _effect.Parameters["Daylight"].SetValue(_world.Time.Daylight);
            _effect.Parameters["Brightness"].SetValue(Brightness);
            _effect.Parameters["FogColor"].SetValue((camera.InLava ? UnderwaterView.LavaFogColor : camera.Underwater ? UnderwaterView.FogColor : atmo.FogColorByte).ToVector3());
            _effect.Parameters["HorizonColor"].SetValue(atmo.HorizonColor);
            _effect.Parameters["ZenithColor"].SetValue(atmo.ZenithColor);
            _effect.Parameters["SunDirection"].SetValue(atmo.SunDirection);
            _effect.Parameters["SunGlowColor"].SetValue(atmo.SunGlowColor);
            _effect.Parameters["SunHorizonGlow"].SetValue(atmo.SunHorizonGlow);
            _effect.Parameters["WaterFog"].SetValue(camera.Underwater && !camera.InLava ? 1f : 0f);
            _effect.Parameters["AtmosphereFog"]?.SetValue(useAtmo ? 1f : 0f);
            _effect.Parameters["FogStart"].SetValue(camera.InLava ? 0f : atmo.FogStart(camera));
            _effect.Parameters["FogEnd"].SetValue(camera.InLava ? 2.5f : atmo.FogEnd(camera));
            _effect.Parameters["RainCover"]?.SetValue(useAtmo ? atmo.RainEffect : 0f);
            _effect.Parameters["SnowCover"]?.SetValue(useAtmo ? MathF.Max(atmo.SnowEffect, atmo.SkyOvercast) : 0f);
            _effect.Parameters["WaterShallowTint"]?.SetValue(atmo.WaterShallowTint == default ? new Vector3(0.45f, 0.80f, 0.98f) : atmo.WaterShallowTint);
            _effect.Parameters["WaterDeepTint"]?.SetValue(atmo.WaterDeepTint == default ? new Vector3(0.10f, 0.24f, 0.48f) : atmo.WaterDeepTint);
            _effect.Parameters["WaterBrightness"]?.SetValue(atmo.WaterBrightness);
            if (!EnhancedWater)
            {
                float legacyStrength = atmo.OutdoorTintStrength;
                float legacyDesat = atmo.OutdoorDesat;
                Vector3 legacyTint = atmo.OutdoorTint == default ? Vector3.One : atmo.OutdoorTint;
                float rEff = atmo.RainEffect, sEff = atmo.SnowEffect;
                float total = rEff + sEff;
                if (atmo.Season == SeasonProfile.Summer && total > 0.001f)
                {
                    float inv = 1f / total;
                    legacyDesat = (0.45f * rEff + 0.32f * sEff) * inv;
                    legacyTint = (new Vector3(0.68f, 0.74f, 0.82f) * rEff + new Vector3(0.76f, 0.86f, 0.96f) * sEff) * inv;
                }
                else if (atmo.Season != SeasonProfile.Summer)
                {
                    legacyDesat = MathF.Max(legacyDesat, atmo.Season == SeasonProfile.NuclearWinter ? 0.68f : 0.10f);
                    if (atmo.Season == SeasonProfile.Autumn) legacyTint = new Vector3(0.84f, 0.90f, 0.96f);
                    else if (atmo.Season == SeasonProfile.Winter) legacyTint = new Vector3(0.76f, 0.86f, 0.98f);
                    else if (atmo.Season == SeasonProfile.NuclearWinter) legacyTint = new Vector3(0.56f, 0.60f, 0.60f);
                }
                _effect.Parameters["OutdoorTintStrength"]?.SetValue(useAtmo ? legacyStrength : 0f);
                _effect.Parameters["OutdoorDesat"]?.SetValue(useAtmo ? legacyDesat : 0f);
                _effect.Parameters["OutdoorTint"]?.SetValue(useAtmo ? legacyTint : Vector3.One);
            }
            else
            {
                _effect.Parameters["OutdoorTintStrength"]?.SetValue(0f);
                _effect.Parameters["OutdoorDesat"]?.SetValue(0f);
                _effect.Parameters["OutdoorTint"]?.SetValue(Vector3.One);
            }
            _effect.Parameters["EnhancedWater"].SetValue(EnhancedWater ? 1f : 0f);
            _effect.Parameters["EmissiveBoost"].SetValue(EmissiveBoost);
            _effect.Parameters["PsxVertexSnap"].SetValue(PsxVertexSnap);
            _effect.Parameters["AspectRatio"].SetValue(_device.Viewport.AspectRatio);
            _effect.Parameters["Texture"].SetValue(_texture);
            _device.Textures[0] = null; _device.Textures[0] = _texture;
            _device.SetVertexBuffer(_buffer);
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            { pass.Apply(); _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _count * 2); }
        }
        finally
        {
            _device.BlendState = blend; _device.DepthStencilState = depth; _device.RasterizerState = raster; _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null; _device.Textures[0] = texture; // Invalidate DesktopGL's cached binding, including after readback.
        }
    }
    internal readonly record struct WaterSortKey(int Index, float Distance) : IComparable<WaterSortKey>
    {
        public int CompareTo(WaterSortKey other)
        {
            int order = other.Distance.CompareTo(Distance);
            return order != 0 ? order : Index.CompareTo(other.Index);
        }
    }
    // Walking changes an already sorted order slightly. Repair it with bounded work;
    // fall back to the normal sort after large motion, never quadratic insertion sorting.
    internal static void UpdateOrder(WaterSortKey[] order, int count)
    {
        int moves = 0, limit = count * 4;
        for (int i = 1; i < count; i++)
        {
            WaterSortKey value = order[i]; int j = i - 1;
            while (j >= 0 && value.CompareTo(order[j]) < 0)
            {
                order[j + 1] = order[j]; j--;
                if (++moves > limit)
                {
                    order[j + 1] = value; Array.Sort(order, 0, count); return;
                }
            }
            order[j + 1] = value;
        }
    }
    public void Dispose()
    {
        _buffer?.Dispose(); _buffer = null; _effect.Dispose(); Array.Clear(_chunks);
        _faces = Array.Empty<WaterFace>(); _vertices = Array.Empty<VertexPositionColorTexture>();
        _order = Array.Empty<WaterSortKey>(); _visible.Clear(); _nextVisible.Clear();
        _count = CachedChunks = CachedFaces = 0;
    }
}
