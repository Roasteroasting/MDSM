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
    private readonly EffectTechnique _legacyTechnique;
    private readonly EffectTechnique _enhancedTechnique;
    private readonly EffectParameter _viewProjectionParam;
    private readonly EffectParameter _vpRow0Param;
    private readonly EffectParameter _vpRow1Param;
    private readonly EffectParameter _vpRow2Param;
    private readonly EffectParameter _cameraPositionParam;
    private readonly EffectParameter _worldOriginOffsetParam;
    private readonly EffectParameter _timeSecondsParam;
    private readonly EffectParameter _daylightParam;
    private readonly EffectParameter _brightnessParam;
    private readonly EffectParameter _fogColorParam;
    private readonly EffectParameter _horizonColorParam;
    private readonly EffectParameter _zenithColorParam;
    private readonly EffectParameter _sunDirectionParam;
    private readonly EffectParameter _sunGlowColorParam;
    private readonly EffectParameter _sunHorizonGlowParam;
    private readonly EffectParameter _waterFogParam;
    private readonly EffectParameter _atmosphereFogParam;
    private readonly EffectParameter _fogStartParam;
    private readonly EffectParameter _fogEndParam;
    private readonly EffectParameter _rainCoverParam;
    private readonly EffectParameter _snowCoverParam;
    private readonly EffectParameter _waterShallowTintParam;
    private readonly EffectParameter _waterDeepTintParam;
    private readonly EffectParameter _waterBrightnessParam;
    private readonly EffectParameter _outdoorTintStrengthParam;
    private readonly EffectParameter _outdoorDesatParam;
    private readonly EffectParameter _outdoorTintParam;
    private readonly EffectParameter _emissiveBoostParam;
    private readonly EffectParameter _psxVertexSnapParam;
    private readonly EffectParameter _aspectRatioParam;
    private readonly EffectParameter _nearFarParam;
    private readonly EffectParameter _reflGridSizeParam;
    private readonly EffectParameter _sceneUvFlipYParam;
    private readonly EffectParameter _hasSceneColorParam;
    private readonly EffectParameter _hasSceneDepthParam;
    private readonly EffectParameter _sceneColorParam;
    private readonly EffectParameter _sceneDepthParam;
    private readonly EffectParameter _splashPosParam;
    private readonly EffectParameter _splashMetaParam;
    private readonly EffectParameter _textureParam;
    private readonly GlSceneCapture _sceneCapture = new();
    private readonly Vector4[] _splashPos = new Vector4[WaterSplashes.Capacity];
    private readonly Vector4[] _splashMeta = new Vector4[WaterSplashes.Capacity];
    private int _waterRebuildCooldown;
    public float Brightness { get; set; }=.5f;
    public bool EnhancedWater { get; set; }
    public bool RainAtmosphere { get; set; } = true;
    public float EmissiveBoost { get; set; }
    public float PsxVertexSnap { get; set; }
    internal int BiomeBlendRadius { get; set; } = MDSM.Core.GameSettings.DefaultBiomeBlend;
    internal void InvalidateAll()
    {
        _sectionRevisions.Clear();
        Array.Fill(_revisions, -1);
    }
    private const double RipplePhasePeriod = 20.0 * Math.PI;
    private const double TimeWrapPeriod = 2000.0 * Math.PI;
    private static float PositiveMod(long value, double period)
    {
        double m = value % period;
        if (m < 0) m += period;
        return (float)m;
    }
    private static float WrapTime(double seconds)
    {
        double m = seconds % TimeWrapPeriod;
        if (m < 0) m += TimeWrapPeriod;
        return (float)m;
    }
    private List<WaterFace>[] _chunks;
    private int[] _revisions;
    private readonly Dictionary<MDSM.Worlds.Streaming.SectionCoord, List<WaterFace>> _sectionFaces = new();
    private readonly Dictionary<MDSM.Worlds.Streaming.SectionCoord, int> _sectionRevisions = new();
    private int _sectionWaterVersion = -1;
    private WaterSortKey[] _order = new WaterSortKey[1024];
    private WaterFace[] _faces = new WaterFace[1024];
    private VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[6144];
    private DynamicVertexBuffer _buffer;
    private Vector3 _lastPosition;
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
    internal bool SectionNeedsBuild(CubicSection section)
        => (section.WaterCount > 0 || _world.Industry.HasAnyRims) && (!_sectionRevisions.TryGetValue(section.Coord, out int rev) || rev != section.WaterRevision);
    internal void EvictSection(MDSM.Worlds.Streaming.SectionCoord coord)
    {
        if (_sectionFaces.Remove(coord, out var faces))
        {
            CachedChunks--;
            CachedFaces -= faces.Count;
            _geometryChanged |= faces.Count > 0;
        }
        _sectionRevisions.Remove(coord);
        _sectionWaterVersion++;
    }
    internal void UploadPreparedSection(MDSM.Worlds.Streaming.SectionCoord coord, List<WaterFace> faces, int revision)
    {
        if (_sectionFaces.Remove(coord, out var old))
        {
            CachedChunks--;
            CachedFaces -= old.Count;
            _geometryChanged |= old.Count > 0;
        }
        _sectionRevisions[coord] = revision;
        if (faces != null && faces.Count > 0)
        {
            _sectionFaces[coord] = faces;
            CachedChunks++;
            CachedFaces += faces.Count;
            _geometryChanged = true;
        }
        _sectionWaterVersion++;
    }
    internal void PrepareSection(CubicSection section)
    {
        if (!SectionNeedsBuild(section)) return;
        if (section.WaterCount == 0 && !_world.Industry.HasAnyRims)
        {
            EvictSection(section.Coord);
            _sectionRevisions[section.Coord] = section.WaterRevision;
            return;
        }
        var faces = new List<WaterFace>();
        WaterMeshBuilder.BuildSection(_world, section, faces, BiomeBlendRadius);
        UploadPreparedSection(section.Coord, faces, section.WaterRevision);
    }
    internal void PrepareChunk(int index)
    {
        if (!NeedsBuild(index)) return;
        Chunk chunk = _world.ChunkAtSlot(index); _revisions[index] = chunk.WaterRevision;
        if (chunk.WaterCount == 0&&!_world.Industry.HasRim(chunk)) { Evict(index); _revisions[index] = chunk.WaterRevision; return; }
        if (_chunks[index] == null) { _chunks[index] = new List<WaterFace>(); CachedChunks++; }
        CachedFaces -= _chunks[index].Count;
        WaterMeshBuilder.Build(_world, chunk, _chunks[index], BiomeBlendRadius);
        CachedFaces += _chunks[index].Count; _geometryChanged = true;
    }

    public WaterRenderer(GraphicsDevice device, TextureAtlas atlas, World world, ChunkRegion region = null)
    {
        _device = device; _world = world; _texture = atlas.Water;
        _ownsRegion = region == null; _region = region ?? new ChunkRegion(world);
        _chunks = new List<WaterFace>[world.ChunkSlotCapacity]; _revisions = new int[world.ChunkSlotCapacity];
        Array.Fill(_revisions, -1);
        _effect = atlas.WaterEffect.Clone();
        _legacyTechnique = _effect.Techniques["WaterSurface"];
        _enhancedTechnique = _effect.Techniques["WaterSurfaceEnhanced"] ?? _legacyTechnique;
        _viewProjectionParam = _effect.Parameters["ViewProjection"];
        _vpRow0Param = _effect.Parameters["VpRow0"];
        _vpRow1Param = _effect.Parameters["VpRow1"];
        _vpRow2Param = _effect.Parameters["VpRow2"];
        _cameraPositionParam = _effect.Parameters["CameraPosition"];
        _worldOriginOffsetParam = _effect.Parameters["WorldOriginOffset"];
        _timeSecondsParam = _effect.Parameters["TimeSeconds"];
        _daylightParam = _effect.Parameters["Daylight"];
        _brightnessParam = _effect.Parameters["Brightness"];
        _fogColorParam = _effect.Parameters["FogColor"];
        _horizonColorParam = _effect.Parameters["HorizonColor"];
        _zenithColorParam = _effect.Parameters["ZenithColor"];
        _sunDirectionParam = _effect.Parameters["SunDirection"];
        _sunGlowColorParam = _effect.Parameters["SunGlowColor"];
        _sunHorizonGlowParam = _effect.Parameters["SunHorizonGlow"];
        _waterFogParam = _effect.Parameters["WaterFog"];
        _atmosphereFogParam = _effect.Parameters["AtmosphereFog"];
        _fogStartParam = _effect.Parameters["FogStart"];
        _fogEndParam = _effect.Parameters["FogEnd"];
        _rainCoverParam = _effect.Parameters["RainCover"];
        _snowCoverParam = _effect.Parameters["SnowCover"];
        _waterShallowTintParam = _effect.Parameters["WaterShallowTint"];
        _waterDeepTintParam = _effect.Parameters["WaterDeepTint"];
        _waterBrightnessParam = _effect.Parameters["WaterBrightness"];
        _outdoorTintStrengthParam = _effect.Parameters["OutdoorTintStrength"];
        _outdoorDesatParam = _effect.Parameters["OutdoorDesat"];
        _outdoorTintParam = _effect.Parameters["OutdoorTint"];
        _emissiveBoostParam = _effect.Parameters["EmissiveBoost"];
        _psxVertexSnapParam = _effect.Parameters["PsxVertexSnap"];
        _aspectRatioParam = _effect.Parameters["AspectRatio"];
        _nearFarParam = _effect.Parameters["NearFar"];
        _reflGridSizeParam = _effect.Parameters["ReflGridSize"];
        _sceneUvFlipYParam = _effect.Parameters["SceneUvFlipY"];
        _hasSceneColorParam = _effect.Parameters["HasSceneColor"];
        _hasSceneDepthParam = _effect.Parameters["HasSceneDepth"];
        _sceneColorParam = _effect.Parameters["SceneColorTexture"];
        _sceneDepthParam = _effect.Parameters["SceneDepthTexture"];
        _splashPosParam = _effect.Parameters["SplashPos"];
        _splashMetaParam = _effect.Parameters["SplashMeta"];
        _textureParam = _effect.Parameters["Texture"];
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
            if (_world.IsInfinite)
            {
                var stale = new List<MDSM.Worlds.Streaming.SectionCoord>();
                foreach (var coord in _sectionRevisions.Keys)
                    if (!_world.TryGetCubicSection(coord, out _)) stale.Add(coord);
                foreach (var coord in stale) EvictSection(coord);
                foreach (var sec in _world.LoadedSections) PrepareSection(sec);
            }
            else
            {
                if (_region.Update(camera.Position, _device.Viewport.AspectRatio, camera.ViewFarPlane, camera.FieldOfView)) foreach (int index in _region.Removed) Evict(index);
                // Standalone water checks use the same bounded region. Gameplay shares terrain's upload budget.
                foreach (int index in _region.Indices) PrepareChunk(index);
            }
        }
        bool originChanged = _originX != _world.OriginX || _originZ != _world.OriginZ;
        if (originChanged) { _geometryChanged = true; _originX = _world.OriginX; _originZ = _world.OriginZ; }
        Vector3 eye = camera.ViewPosition;
        bool rawFaceSetChanged = !_initialized || _geometryChanged || (_world.IsInfinite ? _regionVersion != _sectionWaterVersion : _regionVersion != _region.Version);
        bool movedEnough = !_initialized || Vector3.DistanceSquared(eye, _lastPosition) > 0.25f;
        // During active Infinite streaming, coalesce non-urgent water geometry rebuilds to at most once every 4 frames
        // so full water buffer sorts/uploads never stack on top of terrain upload frames.
        bool faceSetChanged = rawFaceSetChanged;
        if (rawFaceSetChanged && _initialized && _world.IsInfinite && !originChanged && _waterRebuildCooldown > 0)
        {
            _waterRebuildCooldown--;
            faceSetChanged = false;
        }
        else if (rawFaceSetChanged && _world.IsInfinite)
        {
            _waterRebuildCooldown = 3;
        }
        // Pure camera rotation (yaw/pitch) never changes water face order or visible chunk residency;
        // only rebuild/sort/upload when geometry/region changes or camera translates >= 0.5 blocks.
        if (faceSetChanged || movedEnough)
        {
            if (faceSetChanged)
            {
                _count = 0;
                if (_world.IsInfinite)
                {
                    foreach (var pair in _sectionFaces)
                    {
                        var list = pair.Value;
                        if (list == null || list.Count == 0) continue;
                        var coord = pair.Key;
                        Vector3 offset = new(coord.BlockX - _world.OriginX, 0, coord.BlockZ - _world.OriginZ);
                        foreach (WaterFace face in list)
                        {
                            if (_count == _faces.Length) Array.Resize(ref _faces, _faces.Length * 2);
                            _faces[_count++] = face with { A = face.A + offset, B = face.B + offset, C = face.C + offset, D = face.D + offset };
                        }
                    }
                }
                else
                {
                    foreach (int index in _region.Indices)
                    {
                        if (_chunks[index] == null || _chunks[index].Count == 0) continue;
                        Vector3 offset = Vector3.Zero;
                        foreach (WaterFace face in _chunks[index])
                        {
                            if (_count == _faces.Length) Array.Resize(ref _faces, _faces.Length * 2);
                            _faces[_count++] = face with { A = face.A + offset, B = face.B + offset, C = face.C + offset, D = face.D + offset };
                        }
                    }
                }
            }
            // Sort compact keys, computing each distance once rather than comparing and
            // repeatedly copying 52-byte faces/averaging four corners during every comparison.
            if (_order.Length < _count) Array.Resize(ref _order, _faces.Length);
            for (int i = 0; i < _count; i++)
            {
                int index = faceSetChanged ? i : _order[i].Index;
                _order[i] = new WaterSortKey(index, Vector3.DistanceSquared(_faces[index].Center, eye));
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
            _initialized = true;
            if (faceSetChanged)
            {
                _geometryChanged = false;
                _regionVersion = _world.IsInfinite ? _sectionWaterVersion : _region.Version;
            }
            _lastPosition = eye;
        }
        if (_count == 0) return;
        BlendState blend = _device.BlendState; DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler0 = _device.SamplerStates[0];
        SamplerState sampler1 = _device.SamplerStates[1];
        SamplerState sampler2 = _device.SamplerStates[2];
        Texture texture0 = _device.Textures[0];
        Texture texture1 = _device.Textures[1];
        Texture texture2 = _device.Textures[2];
        var atmo = WorldAtmosphere.Evaluate(_world.Time, RainAtmosphere);
        bool useAtmo = !camera.Underwater && !camera.InLava;
        bool wantSsr = EnhancedWater && useAtmo;
        if (wantSsr)
            _sceneCapture.Capture(_device, EmissiveBoost > 0.001f);
        try
        {
            _device.BlendState = BlendState.NonPremultiplied;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            _device.RasterizerState = RasterizerState.CullNone;
            _device.SamplerStates[0] = EnhancedWater ? SamplerState.PointWrap : SamplerState.PointClamp;
            _device.SamplerStates[1] = SamplerState.PointClamp;
            _device.SamplerStates[2] = SamplerState.PointClamp;
            _device.Textures[0] = _texture;
            _viewProjectionParam.SetValue(viewProjection);
            _vpRow0Param?.SetValue(new Vector4(viewProjection.M11, viewProjection.M12, viewProjection.M13, viewProjection.M14));
            _vpRow1Param?.SetValue(new Vector4(viewProjection.M21, viewProjection.M22, viewProjection.M23, viewProjection.M24));
            _vpRow2Param?.SetValue(new Vector4(viewProjection.M31, viewProjection.M32, viewProjection.M33, viewProjection.M34));
            _cameraPositionParam.SetValue(eye);
            _worldOriginOffsetParam.SetValue(new Vector2(PositiveMod(_world.OriginX, RipplePhasePeriod), PositiveMod(_world.OriginZ, RipplePhasePeriod)));
            _timeSecondsParam.SetValue(WrapTime(_world.Weather.MotionSeconds));
            _daylightParam.SetValue(_world.Time.Daylight);
            _brightnessParam.SetValue(Brightness);
            _fogColorParam.SetValue((camera.InLava ? UnderwaterView.LavaFogColor : camera.Underwater ? UnderwaterView.FogColor : atmo.FogColorByte).ToVector3());
            _horizonColorParam?.SetValue(atmo.HorizonColor);
            _zenithColorParam?.SetValue(atmo.ZenithColor);
            _sunDirectionParam?.SetValue(atmo.SunDirection);
            _sunGlowColorParam?.SetValue(atmo.SunGlowColor);
            _sunHorizonGlowParam?.SetValue(atmo.SunHorizonGlow);
            _waterFogParam.SetValue(camera.Underwater && !camera.InLava ? 1f : 0f);
            _atmosphereFogParam?.SetValue(useAtmo ? 1f : 0f);
            _fogStartParam.SetValue(camera.InLava ? 0f : atmo.FogStart(camera));
            _fogEndParam.SetValue(camera.InLava ? 2.5f : atmo.FogEnd(camera));
            _rainCoverParam?.SetValue(useAtmo ? atmo.RainEffect : 0f);
            _snowCoverParam?.SetValue(useAtmo ? MathF.Max(atmo.SnowEffect, atmo.SkyOvercast) : 0f);
            _waterShallowTintParam?.SetValue(atmo.WaterShallowTint == default ? new Vector3(0.45f, 0.80f, 0.98f) : atmo.WaterShallowTint);
            _waterDeepTintParam?.SetValue(atmo.WaterDeepTint == default ? new Vector3(0.10f, 0.24f, 0.48f) : atmo.WaterDeepTint);
            _waterBrightnessParam?.SetValue(atmo.WaterBrightness);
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
                _outdoorTintStrengthParam?.SetValue(useAtmo ? legacyStrength : 0f);
                _outdoorDesatParam?.SetValue(useAtmo ? legacyDesat : 0f);
                _outdoorTintParam?.SetValue(useAtmo ? legacyTint : Vector3.One);
            }
            else
            {
                _outdoorTintStrengthParam?.SetValue(0f);
                _outdoorDesatParam?.SetValue(0f);
                _outdoorTintParam?.SetValue(Vector3.One);
            }
            _emissiveBoostParam?.SetValue(EmissiveBoost);
            _psxVertexSnapParam?.SetValue(PsxVertexSnap);
            _aspectRatioParam?.SetValue(_device.Viewport.AspectRatio);
            int vpW = Math.Max(1, _device.Viewport.Width);
            int vpH = Math.Max(1, _device.Viewport.Height);
            int pixelStep = Math.Max(1, vpH / 300);
            _nearFarParam?.SetValue(new Vector2(0.05f, camera.ViewFarPlane));
            _reflGridSizeParam?.SetValue(new Vector2((float)vpW / pixelStep, (float)vpH / pixelStep));
            bool hasColor = wantSsr && _sceneCapture.HasSceneColor && _sceneCapture.ColorTexture != null;
            bool hasDepth = wantSsr && _sceneCapture.HasSceneDepth && _sceneCapture.DepthTexture != null;
            _sceneUvFlipYParam?.SetValue(_sceneCapture.UvFlipY);
            _hasSceneColorParam?.SetValue(hasColor ? 1f : 0f);
            _hasSceneDepthParam?.SetValue(hasDepth ? 1f : 0f);
            _sceneColorParam?.SetValue(hasColor ? _sceneCapture.ColorTexture : null);
            _sceneDepthParam?.SetValue(hasDepth ? _sceneCapture.DepthTexture : null);
            _world.WaterSplashes.FillShaderUniforms(_world.OriginX, _world.OriginZ, _splashPos, _splashMeta);
            _splashPosParam?.SetValue(_splashPos);
            _splashMetaParam?.SetValue(_splashMeta);
            _textureParam.SetValue(_texture);
            _device.Textures[0] = null; _device.Textures[1] = null; _device.Textures[2] = null;
            _device.Textures[0] = _texture;
            if (hasColor) _device.Textures[1] = _sceneCapture.ColorTexture;
            if (hasDepth) _device.Textures[2] = _sceneCapture.DepthTexture;
            _effect.CurrentTechnique = EnhancedWater ? _enhancedTechnique : _legacyTechnique;
            _device.SetVertexBuffer(_buffer);
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            { pass.Apply(); _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _count * 2); }
        }
        finally
        {
            _sceneColorParam?.SetValue((Texture2D)null);
            _sceneDepthParam?.SetValue((Texture2D)null);
            _device.BlendState = blend; _device.DepthStencilState = depth; _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler0; _device.SamplerStates[1] = sampler1; _device.SamplerStates[2] = sampler2;
            _device.Textures[0] = null; _device.Textures[0] = texture0; // Invalidate DesktopGL's cached binding, including after readback.
            _device.Textures[1] = null; _device.Textures[1] = texture1;
            _device.Textures[2] = null; _device.Textures[2] = texture2;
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
        _sceneCapture.Dispose();
        _buffer?.Dispose(); _buffer = null; _effect.Dispose(); Array.Clear(_chunks);
        _sectionFaces.Clear(); _sectionRevisions.Clear();
        _faces = Array.Empty<WaterFace>(); _vertices = Array.Empty<VertexPositionColorTexture>();
        _order = Array.Empty<WaterSortKey>();
        _count = CachedChunks = CachedFaces = 0;
    }
}
