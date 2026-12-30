using System;
using System.Diagnostics;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

public sealed partial class WorldRenderer : IDisposable
{
    public static readonly Color SkyColor = new(143, 190, 232);
    public const float FogStart = 80, FogEnd = 144;
    private readonly GraphicsDevice _device;
    private readonly Effect _terrainEffect;
    private readonly EffectParameter _viewProjectionParam;
    private readonly EffectParameter _chunkOffsetParam;
    private readonly EffectParameter _textureParam;
    private readonly EffectParameter _shadowMapParam;
    private readonly EffectParameter _lightVpParam;
    private readonly EffectParameter _shadowStrengthParam;
    private readonly EffectParameter _shadowTexelSizeParam;
    private readonly EffectParameter _shadowPcfModeParam;
    private readonly EffectParameter _shadowSunDirParam;
    private readonly EffectParameter _emissiveBoostParam;
    private readonly EffectParameter _psxVertexSnapParam;
    private readonly TextureAtlas _atlas;
    private readonly Texture2D _textTexture;
    private readonly SkyRenderer _sky;
    private readonly ShadowMapRenderer _shadows;
    private bool _preparedForShadow;
    private readonly ParticleRenderer _particles;
    private readonly WeatherRenderer _weather;
    private readonly FireflyParticles _fireflies;
    private long _lastFireflyTicks;
    private readonly BurningRenderer _burning;
    private readonly UnderwaterView _underwater;
    private readonly MiningCracks _cracks;
    internal const float FullbrightBrightness = 8.125f; // 0.025 + 0.12 * 8.125 = 1.000 exactly in shaders.
    public float Brightness { get; set; }=.5f;
    public bool Fullbright { get; set; }
    public bool ShowChunkBorders { get; set; }
    private readonly VertexPositionColor[] _borderLines = new VertexPositionColor[512];
    private float EffectiveBrightness => Fullbright ? FullbrightBrightness : Brightness;
    public bool ShadowsEnabled { get; set; }
    public bool EnhancedWater { get; set; }
    public bool RainAtmosphere { get; set; } = true;
    public float EmissiveBoost { get; set; }
    public float PsxVertexSnap { get; set; }
    internal ShadowMapRenderer Shadows => _shadows;
    internal WeatherRenderer Weather => _weather;
    internal FireflyParticles Fireflies => _fireflies;
    internal BurningRenderer Burning => _burning;
    private bool _smoothLighting;
    public bool SmoothLighting
    {
        get=>_smoothLighting;
        set
        {
            if(_smoothLighting==value)return;
            _smoothLighting=value;_builder.SmoothLighting=value;_building=-1;
            if(value)_world.MeshGeometryChanged+=InvalidateCorner;else _world.MeshGeometryChanged-=InvalidateCorner;
            // Preserve old GPU geometry until each bounded replacement is ready.
            // No world revision, light propagation, water mesh or save data changes.
            if(_world.IsInfinite)InvalidateAllInfiniteSections();
            else foreach(int index in _region.Indices)_meshes[index]?.Invalidate();
        }
    }
    private bool _fancyGraphics=true;
    private SeasonProfile _lastFoliageProfile;
    public bool FancyGraphics
    {
        get=>_fancyGraphics;
        set
        {
            if(_fancyGraphics==value)return;
            _fancyGraphics=value;_builder.FancyGraphics=value;_building=-1;
            if(_world.IsInfinite)InvalidateAllInfiniteSections();
            else foreach(int index in _region.Indices)_meshes[index]?.Invalidate();
        }
    }
    private int _biomeBlendRadius = MDSM.Core.GameSettings.DefaultBiomeBlend;
    public int BiomeBlendRadius
    {
        get=>_biomeBlendRadius;
        set
        {
            int clamped=Math.Clamp(value,MDSM.Core.GameSettings.MinimumBiomeBlend,MDSM.Core.GameSettings.MaximumBiomeBlend);
            if(_biomeBlendRadius==clamped)return;
            _biomeBlendRadius=clamped;_builder.BiomeBlendRadius=clamped;_water.BiomeBlendRadius=clamped;_water.InvalidateAll();_building=-1;
            if(_world.IsInfinite)InvalidateAllInfiniteSections();
            else foreach(int index in _region.Indices)_meshes[index]?.Invalidate();
        }
    }
    private void InvalidateCorner(Point3 cell)
    {
        int x=MDSM.Worlds.Streaming.Coordinates.Mod(cell.X,16),z=MDSM.Worlds.Streaming.Coordinates.Mod(cell.Z,16);
        if(_world.IsInfinite)
        {
            int y=cell.Y&15;
            if((x==0||x==15)||(z==0||z==15)||(y==0||y==15))
            {
                var sc=MDSM.Worlds.Streaming.SectionCoord.At(cell.X,cell.Y,cell.Z);
                int ox=x==0?-1:x==15?1:0, oz=z==0?-1:z==15?1:0, oy=y==0?-1:y==15?1:0;
                if(ox!=0&&oz!=0)_world.MarkSectionDirty(new(sc.X+ox,sc.Y,sc.Z+oz));
                if(ox!=0&&oy!=0)_world.MarkSectionDirty(new(sc.X+ox,sc.Y+oy,sc.Z));
                if(oz!=0&&oy!=0)_world.MarkSectionDirty(new(sc.X,sc.Y+oy,sc.Z+oz));
                if(ox!=0&&oy!=0&&oz!=0)_world.MarkSectionDirty(new(sc.X+ox,sc.Y+oy,sc.Z+oz));
            }
            return;
        }
        if((x==0||x==15)&&(z==0||z==15))
            _world.MarkDirty(MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.X,16)+(x==0?-1:1),MDSM.Worlds.Streaming.Coordinates.FloorDiv(cell.Z,16)+(z==0?-1:1));
    }
    private readonly ChunkMeshBuilder _industrialBuilder=new();
    private readonly BasicEffect _selectionEffect;
    private readonly World _world;
    private readonly DroppedItemRenderer _items;
    private readonly FallingBlockRenderer _falling;
    private readonly WaterRenderer _water;
    private readonly ChunkRegion _region;
    private ChunkMesh[] _meshes;
    private ChunkMesh[] _visible;
    private readonly Queue<ChunkMesh> _retiring=new(2048);
    private long _retiringBytes;
    public int RetiringChunks=>_retiring.Count;
    private readonly ChunkMeshBuilder _builder = new();
    private int _building=-1,_buildRevision;
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private readonly VertexPositionColor[] _outline = new VertexPositionColor[24];
    private readonly Vector3[] _corners = new Vector3[8];
    private static readonly int[] OutlineEdges = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
    public int VisibleChunks { get; private set; }
    public int RebuiltChunks { get; private set; }
    public int PreparedChunks { get; private set; }
    public const int MaximumBuildsPerFrame = 4;
    public const double BuildBudgetMilliseconds = 3;
    public int ResidentChunks => _region.Indices.Count;
    public int ResidentLimit => Math.Min(_world.ChunkCount, _region.MaximumCount);
    public int MeshedChunks { get; private set; }
    public int GpuChunks { get; private set; }
    public int PendingChunks { get; private set; }
    internal double PrepareMilliseconds {get;private set;}
    internal double TerrainBuildMilliseconds {get;private set;}
    internal double WaterBuildMilliseconds {get;private set;}
    public long BufferBytes { get; private set; }
    internal long VertexCount { get; private set; }
    internal long DrawnVertices { get { long total = 0; for (int i = 0; i < VisibleChunks; i++) total += _visible[i].VertexCount; return total; } }
    internal WaterRenderer Water => _water;
    internal bool TowerLightReady=>_world.Lighting.TowerReady;
    internal long DynamicBufferBytes => _items.BufferBytes + _falling.BufferBytes + _water.BufferBytes;
    public bool PrepareInitialMeshes(int budget = MaximumBuildsPerFrame)
    {
        var camera = new Camera { Position = _world.Spawn + Vector3.Up * Player.StandingEyeHeight };
        return PrepareInitialMeshes(camera, budget);
    }
    internal bool PrepareInitialMeshes(Camera camera, int budget = MaximumBuildsPerFrame)
    {
        Prepare(camera, budget,initial:true);
        if(_world.IsInfinite)
        {
            var p=_world.AbsolutePosition(camera.Position);
            var c=MDSM.Worlds.Streaming.SectionCoord.At((long)Math.Floor(p.X),(int)Math.Floor(p.Y),(long)Math.Floor(p.Z));
            for(int dy=-2;dy<=2;dy++)
            for(int dz=-1;dz<=1;dz++)
            for(int dx=-1;dx<=1;dx++)
            {
                var sc=new MDSM.Worlds.Streaming.SectionCoord(c.X+dx,c.Y+dy,c.Z+dz);
                if(!_world.TryGetCubicSection(sc,out var sec))continue;
                if(!_sectionBuiltRevisions.TryGetValue(sc,out int rev)||rev!=sec.Revision||_water.SectionNeedsBuild(sec))return false;
            }
            return true;
        }
        return PendingChunks == 0 && _retiring.Count==0;
    }

    // All creation/uploads/evictions happen here on the graphics thread. No CPU mesh cache.
    internal void Prepare(Camera camera, int budget = MaximumBuildsPerFrame,bool initial=false)
    {
        SeasonProfile currentProfile = _world.Seasons.Profile;
        if (currentProfile != _lastFoliageProfile)
        {
            _lastFoliageProfile = currentProfile;
            _builder.FoliageProfile = currentProfile;
            _building = -1;
            if(_world.IsInfinite)InvalidateAllInfiniteSections();
            else foreach (int index in _region.Indices) _meshes[index]?.Invalidate();
        }
        if(_world.IsInfinite){PrepareUnifiedSections(camera,initial?budget:Math.Max(budget,4),initial);return;}
        long start = Stopwatch.GetTimestamp();
        _frustum.Matrix = camera.View * camera.Projection(_device.Viewport.AspectRatio);
        if (_region.Update(camera.Position, _device.Viewport.AspectRatio, camera.ViewFarPlane, camera.FieldOfView))
            foreach (int index in _region.Removed)
            {if(_meshes[index] is ChunkMesh old){_retiring.Enqueue(old);_retiringBytes+=old.BufferBytes;}_meshes[index] = null; _water.Evict(index);}
        for(int i=0;i<MaximumBuildsPerFrame && _retiring.TryDequeue(out var old);i++){_retiringBytes-=old.BufferBytes;old.Dispose();}
        RebuiltChunks = 0;TerrainBuildMilliseconds=WaterBuildMilliseconds=0;
        _world.Lighting.FlushChanges();
        if(_building>=0 && (!_region.Contains(_building) || _world.Chunks[_building].Revision!=_buildRevision))_building=-1;
        while (RebuiltChunks < budget)
        {
            int next = -1; float priority = float.MaxValue;
            foreach (int index in _region.Indices)
            {
                ChunkMesh mesh = _meshes[index];
                Chunk chunk = _world.Chunks[index];
                if (mesh != null && !mesh.NeedsBuild && !_water.NeedsBuild(index)) continue;
                float dx = chunk.OriginX + 8 - camera.Position.X, dz = chunk.OriginZ + 8 - camera.Position.Z;
                float score = dx * dx + dz * dz;
                if (mesh != null && mesh.NeedsBuild) score -= 1000000; // Edits first, keeping the old mesh until replaced.
                else if (!_frustum.Intersects(chunk.Bounds) && score > 32 * 32) score += 100000;
                if (score < priority) { next = index; priority = score; }
            }
            if (next < 0) break;
            if(_building>=0 && next!=_building && _meshes[next]?.NeedsBuild==true)_building=-1;
            if(_building>=0)next=_building;
            Chunk nextChunk=_world.Chunks[next];
            if(_building<0 && _meshes[next]!=null && !_meshes[next].NeedsBuild)
            {
                long waterStart=Stopwatch.GetTimestamp();_water.PrepareChunk(next);WaterBuildMilliseconds+=Stopwatch.GetElapsedTime(waterStart).TotalMilliseconds;
                RebuiltChunks++;PreparedChunks++;
                if(Stopwatch.GetElapsedTime(start).TotalMilliseconds>=(initial?BuildBudgetMilliseconds:1))break;
                continue;
            }
            if(_building<0)
            {
                double lightBudget=initial?3:.35;
                if(!_world.Lighting.PreparePage(nextChunk.X,nextChunk.Z,lightBudget))break;
                _building=next;_buildRevision=nextChunk.Revision;_builder.BeginBuild(_world,nextChunk);
            }
            long buildStart=Stopwatch.GetTimestamp();
            float editX=nextChunk.OriginX+8-camera.Position.X,editZ=nextChunk.OriginZ+8-camera.Position.Z;
            double slice=_meshes[next]?.NeedsBuild==true && editX*editX+editZ*editZ<22*22?2:.55;
            long deadline=initial?long.MaxValue:buildStart+(long)(slice*Stopwatch.Frequency/1000);
            bool complete=_builder.AdvanceBuild(deadline);TerrainBuildMilliseconds+=Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;
            if(!complete)break;
            _meshes[next] ??= new ChunkMesh(_device, _world.Chunks[next]);
            buildStart=Stopwatch.GetTimestamp();_meshes[next].UploadPrepared(_builder,_buildRevision);TerrainBuildMilliseconds+=Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;_building=-1;
            buildStart=Stopwatch.GetTimestamp();
            _water.PrepareChunk(next);
            WaterBuildMilliseconds+=Stopwatch.GetElapsedTime(buildStart).TotalMilliseconds;
            RebuiltChunks++; PreparedChunks++;
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= (initial?BuildBudgetMilliseconds:1)) break;
        }
        MeshedChunks = GpuChunks = PendingChunks = 0;BufferBytes=_retiringBytes;VertexCount = 0;
        foreach (int index in _region.Indices)
        {
            ChunkMesh mesh = _meshes[index];
            if (mesh == null || mesh.NeedsBuild || _water.NeedsBuild(index)) PendingChunks++;
            if (mesh == null) continue;
            MeshedChunks++; if (mesh.BufferBytes > 0) GpuChunks++;
            BufferBytes += mesh.BufferBytes; VertexCount += mesh.VertexCount;
        }
        PrepareMilliseconds=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    public WorldRenderer(GraphicsDevice device, TextureAtlas atlas, World world)
    {
        _device = device;
        _underwater=new UnderwaterView(device,atlas.Water,atlas.Texture);
        _cracks=new MiningCracks(device,atlas);
        _world = world;
        _lastFoliageProfile = world.Seasons.Profile;
        _builder.FoliageProfile = _lastFoliageProfile;
        _atlas=atlas;
        _textTexture=atlas.Text;_sky=new SkyRenderer(device,atlas.Texture,atlas.SkyEffect);
        _shadows=new ShadowMapRenderer(device,atlas.ShadowDepthEffect);
        _particles=new ParticleRenderer(device,atlas);
        _weather=new WeatherRenderer(device);
        _fireflies=new FireflyParticles(device);
        _lastFireflyTicks=Stopwatch.GetTimestamp();
        _burning=new BurningRenderer(device,atlas.Texture);
        _items = new DroppedItemRenderer(device, atlas);
        _falling = new FallingBlockRenderer(device, atlas);
        _region = new ChunkRegion(world);
        _water = new WaterRenderer(device, atlas, world, _region);
        _meshes = new ChunkMesh[world.ChunkSlotCapacity];
        _visible = new ChunkMesh[world.ChunkSlotCapacity];
        _terrainEffect = atlas.LightingEffect.Clone();
        _viewProjectionParam = _terrainEffect.Parameters["ViewProjection"];
        _chunkOffsetParam = _terrainEffect.Parameters["ChunkOffset"];
        _textureParam = _terrainEffect.Parameters["Texture"];
        _shadowMapParam = _terrainEffect.Parameters["ShadowMap"];
        _lightVpParam = _terrainEffect.Parameters["LightViewProjection"];
        _shadowStrengthParam = _terrainEffect.Parameters["ShadowStrength"];
        _shadowTexelSizeParam = _terrainEffect.Parameters["ShadowTexelSize"];
        _shadowPcfModeParam = _terrainEffect.Parameters["ShadowPcfMode"];
        _shadowSunDirParam = _terrainEffect.Parameters["ShadowSunDirection"];
        _emissiveBoostParam = _terrainEffect.Parameters["EmissiveBoost"];
        _psxVertexSnapParam = _terrainEffect.Parameters["PsxVertexSnap"];
        _selectionEffect = new BasicEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true
        };
    }

    internal void RenderShadowMap(
        Camera camera,
        PassiveMobRenderer mobs = null,
        PassiveMobPopulation passive = null,
        HostilePopulation hostiles = null,
        RemotePlayerRenderer playerRenderer = null,
        PlayerVisualState? localPlayer = null,
        IReadOnlyList<MDSM.Networking.RemotePlayerVisual> remotePlayers = null)
    {
        camera.InLava = UnderwaterView.SubmergedInLava(_world, camera);
        camera.Underwater = !camera.InLava && UnderwaterView.Submerged(_world, camera);
        _world.Lighting.UpdateTowers();
        Prepare(camera);
        _preparedForShadow = true;
        var atmo = WorldAtmosphere.Evaluate(_world.Time, RainAtmosphere);
        _shadows.Render(_world, camera, _atlas, _meshes, _region, in atmo, ShadowsEnabled, _fancyGraphics, mobs, passive, hostiles, playerRenderer, localPlayer, remotePlayers, _world.IsInfinite ? _sectionMeshes.Values : null);
    }

    public void Draw(Camera camera, BlockHit? selection, DroppedItems items = null, float miningProgress = 0, float fallingInterpolation = 1, Point3? miningTarget=null)
    {
        camera.InLava=UnderwaterView.SubmergedInLava(_world,camera);
        camera.Underwater=!camera.InLava && UnderwaterView.Submerged(_world,camera);
        if(camera.InLava)_device.Clear(ClearOptions.Target|ClearOptions.DepthBuffer,UnderwaterView.LavaFogColor,1,0);
        else if(camera.Underwater)_device.Clear(ClearOptions.Target|ClearOptions.DepthBuffer,UnderwaterView.FogColor,1,0);
        Matrix view = camera.View;
        Matrix projection = camera.Projection(_device.Viewport.AspectRatio);
        Matrix viewProjection = view * projection;
        _frustum.Matrix = viewProjection;
        VisibleChunks = 0;
        if (!_preparedForShadow)
        {
            _world.Lighting.UpdateTowers();
            Prepare(camera);
        }
        _preparedForShadow = false;
        var atmo = WorldAtmosphere.Evaluate(_world.Time, RainAtmosphere);
        if(!camera.Underwater && !camera.InLava)_sky.DrawSky(camera,_world.Time,in atmo,EmissiveBoost);
        if (_world.IsInfinite)
        {
            long ox = _world.OriginX, oz = _world.OriginZ;
            foreach (var mesh in _sectionMeshes.Values)
            {
                if (!mesh.HasGeometry || !_frustum.Intersects(mesh.RelativeBounds(ox, oz))) continue;
                if (VisibleChunks == _visible.Length) Array.Resize(ref _visible, Math.Max(64, _visible.Length * 2));
                _visible[VisibleChunks++] = mesh;
            }
            VisibleCubicSections = VisibleChunks;
        }
        else
        {
            foreach (int index in _region.Indices)
            {
                ChunkMesh mesh = _meshes[index];
                if (mesh != null && mesh.HasGeometry && _frustum.Intersects(mesh.Bounds))
                    _visible[VisibleChunks++] = mesh;
            }
        }

        // SpriteBatch changes these states, so restore them every frame.
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.PointClamp;
        var season = _world.Seasons.Current;
        Texture2D terrainTexture=_atlas.Terrain(season,_fancyGraphics);
        float effectiveBrightness = EffectiveBrightness;
        FlatLighting.Apply(_terrainEffect,_device,terrainTexture,_world,camera,effectiveBrightness,.5f,atmosphere:true,rainAtmosphere:RainAtmosphere);
        if (Fullbright) _terrainEffect.Parameters["OutdoorTintStrength"]?.SetValue(0f);
        _emissiveBoostParam?.SetValue(EmissiveBoost);
        _psxVertexSnapParam?.SetValue(PsxVertexSnap);
        bool useShadows = !Fullbright && ShadowsEnabled && _shadows.ShadowStrength > 0.001f && _shadows.ShadowMap != null && !camera.Underwater && !camera.InLava;
        if (useShadows)
        {
            _lightVpParam?.SetValue(_shadows.LightViewProjection);
            _shadowStrengthParam?.SetValue(_shadows.ShadowStrength);
            _shadowTexelSizeParam?.SetValue(_shadows.TexelSize);
            _shadowPcfModeParam?.SetValue(_fancyGraphics ? 1f : 0f);
            _shadowSunDirParam?.SetValue(_shadows.ShadowSunDirection);
            _shadowMapParam?.SetValue(_shadows.ShadowMap);
            _device.SamplerStates[1] = SamplerState.PointClamp;
            _device.Textures[1] = null;
            _device.Textures[1] = _shadows.ShadowMap;
        }
        else
        {
            _shadowStrengthParam?.SetValue(0f);
        }
        foreach (EffectPass pass in _terrainEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            int boundPage = 0;
            for (int i = 0; i < VisibleChunks; i++)
            {
                ChunkMesh mesh = _visible[i];
                if (mesh.SinglePageZero)
                {
                    if (boundPage != 0) { _textureParam.SetValue(terrainTexture); boundPage = 0; if (!_world.IsInfinite) pass.Apply(); }
                    if (_world.IsInfinite) ApplyChunkTransform(mesh, in viewProjection, pass);
                    mesh.DrawSinglePage0();
                }
                else
                {
                    if (_world.IsInfinite) ApplyChunkTransform(mesh, in viewProjection, pass);
                    mesh.BindVertexBuffer();
                    ReadOnlySpan<TextureBatch> batches = mesh.Batches;
                    for (int bi = 0; bi < batches.Length; bi++)
                    {
                        ref readonly TextureBatch batch = ref batches[bi];
                        if (batch.Page != boundPage)
                        {
                            _textureParam.SetValue(_atlas.TerrainPage(batch.Page, season, _fancyGraphics));
                            pass.Apply();
                            boundPage = batch.Page;
                        }
                        _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3);
                    }
                }
            }
            if (boundPage != 0) { _textureParam.SetValue(terrainTexture); pass.Apply(); }
            if (_world.IsInfinite) _viewProjectionParam.SetValue(viewProjection);
        }
        _chunkOffsetParam?.SetValue(Vector3.Zero);
        if (useShadows)
        {
            _shadowMapParam?.SetValue((Texture2D)null);
            _device.Textures[1] = null;
        }

        DrawIndustrial(camera);
        bool signs=false;for(int i=0;i<VisibleChunks;i++)signs|=_visible[i].HasText;
        if(signs)
        {
            FlatLighting.Apply(_terrainEffect,_device,_textTexture,_world,camera,effectiveBrightness,.5f,atmosphere:true,rainAtmosphere:RainAtmosphere);
            if (Fullbright) _terrainEffect.Parameters["OutdoorTintStrength"]?.SetValue(0f);
            _psxVertexSnapParam?.SetValue(PsxVertexSnap);
            foreach(var pass in _terrainEffect.CurrentTechnique.Passes)
            {pass.Apply();for(int i=0;i<VisibleChunks;i++){if(!_visible[i].HasText)continue;if(_world.IsInfinite)ApplyChunkTransform(_visible[i],in viewProjection,pass);_visible[i].DrawText();}}
            _chunkOffsetParam?.SetValue(Vector3.Zero);
            // Keep the established terrain binding contract for later entity,
            // water and screenshot passes, including HUD-hidden frames.
            _device.Textures[0]=null;_device.Textures[0]=terrainTexture;
        }
        _shadowStrengthParam?.SetValue(0f);
        _emissiveBoostParam?.SetValue(0f);
        _psxVertexSnapParam?.SetValue(0f);

        _items.Draw(camera, items,_world,effectiveBrightness,fallingInterpolation,RainAtmosphere);
        _falling.Draw(camera, _world.Gravity, fallingInterpolation,_world,effectiveBrightness,RainAtmosphere);
        var cracking=miningTarget;
        if(cracking.HasValue)_cracks.Draw(_world,camera,cracking.Value,miningProgress);
        if (selection is BlockHit hit)
            DrawSelection(hit, camera, miningProgress);
        if (ShowChunkBorders)
            DrawChunkBorders(camera);
    }

    private void DrawChunkBorders(Camera camera)
    {
        var abs = _world.AbsolutePosition(camera.Position);
        long cx = MDSM.Worlds.Streaming.Coordinates.FloorDiv16((long)Math.Floor(abs.X));
        int cy = (int)Math.Floor(abs.Y) >> 4;
        long cz = MDSM.Worlds.Streaming.Coordinates.FloorDiv16((long)Math.Floor(abs.Z));
        float ox = cx * 16 - _world.OriginX;
        int oy = cy * 16;
        float oz = cz * 16 - _world.OriginZ;
        int yLo = Math.Max(_world.MinY, oy - 48);
        int yHi = Math.Min(_world.MaxY, oy + 64);

        int count = 0;
        void AddLine(Vector3 a, Vector3 b, Color color)
        {
            if (count + 2 > _borderLines.Length) return;
            _borderLines[count++] = new VertexPositionColor(a, color);
            _borderLines[count++] = new VertexPositionColor(b, color);
        }

        Color columnColor = new(255, 220, 60);
        Color sectionColor = new(70, 235, 255);
        Color neighborColor = new(70, 140, 220);

        // Current chunk column corner pillars & 16-block horizontal rings.
        AddLine(new(ox, yLo, oz), new(ox, yHi, oz), columnColor);
        AddLine(new(ox + 16, yLo, oz), new(ox + 16, yHi, oz), columnColor);
        AddLine(new(ox + 16, yLo, oz + 16), new(ox + 16, yHi, oz + 16), columnColor);
        AddLine(new(ox, yLo, oz + 16), new(ox, yHi, oz + 16), columnColor);
        for (int ry = yLo; ry <= yHi; ry += 16)
        {
            if (ry == oy || ry == oy + 16) continue;
            AddLine(new(ox, ry, oz), new(ox + 16, ry, oz), columnColor);
            AddLine(new(ox + 16, ry, oz), new(ox + 16, ry, oz + 16), columnColor);
            AddLine(new(ox + 16, ry, oz + 16), new(ox, ry, oz + 16), columnColor);
            AddLine(new(ox, ry, oz + 16), new(ox, ry, oz), columnColor);
        }

        // Adjacent neighbor column corners (soft blue).
        int nyLo = Math.Max(_world.MinY, oy - 16);
        int nyHi = Math.Min(_world.MaxY, oy + 32);
        for (int dz = -1; dz <= 2; dz++)
        for (int dx = -1; dx <= 2; dx++)
        {
            if (dx is 0 or 1 && dz is 0 or 1) continue;
            float px = ox + dx * 16;
            float pz = oz + dz * 16;
            AddLine(new(px, nyLo, pz), new(px, nyHi, pz), neighborColor);
        }

        // Current 16x16x16 cubic section box (bright cyan, slightly inset to avoid z-fighting with column corners).
        const float eps = 0.01f;
        float x0 = ox + eps, x1 = ox + 16 - eps;
        float z0 = oz + eps, z1 = oz + 16 - eps;
        float y0 = oy + eps, y1 = oy + 16 - eps;
        AddLine(new(x0, y0, z0), new(x1, y0, z0), sectionColor);
        AddLine(new(x1, y0, z0), new(x1, y0, z1), sectionColor);
        AddLine(new(x1, y0, z1), new(x0, y0, z1), sectionColor);
        AddLine(new(x0, y0, z1), new(x0, y0, z0), sectionColor);
        AddLine(new(x0, y1, z0), new(x1, y1, z0), sectionColor);
        AddLine(new(x1, y1, z0), new(x1, y1, z1), sectionColor);
        AddLine(new(x1, y1, z1), new(x0, y1, z1), sectionColor);
        AddLine(new(x0, y1, z1), new(x0, y1, z0), sectionColor);
        AddLine(new(x0, y0, z0), new(x0, y1, z0), sectionColor);
        AddLine(new(x1, y0, z0), new(x1, y1, z0), sectionColor);
        AddLine(new(x1, y0, z1), new(x1, y1, z1), sectionColor);
        AddLine(new(x0, y0, z1), new(x0, y1, z1), sectionColor);

        if (count == 0) return;
        _selectionEffect.World = Matrix.Identity;
        _selectionEffect.View = camera.View;
        _selectionEffect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        _selectionEffect.VertexColorEnabled = true;
        _selectionEffect.FogEnabled = false;
        var prevDepth = _device.DepthStencilState;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        foreach (EffectPass pass in _selectionEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.LineList, _borderLines, 0, count / 2);
        }
        _device.DepthStencilState = prevDepth;
    }

    internal double LastWaterMilliseconds { get; private set; }
    internal double LastParticlesMilliseconds { get; private set; }

    public void DrawWater(Camera camera)
    {
        long t0 = Stopwatch.GetTimestamp();
        _burning.Draw(camera,_world,RainAtmosphere);
        long t1 = Stopwatch.GetTimestamp();
        bool drawCloudsBeforeWater = !camera.Underwater && !camera.InLava && camera.ViewPosition.Y < 131f;
        if (drawCloudsBeforeWater)
            _sky.DrawClouds(camera,_world.Time,_world.Seed,_world.Weather.MotionSeconds,_world.OriginX,_world.OriginZ,_fancyGraphics,RainAtmosphere);
        long tWaterStart = Stopwatch.GetTimestamp();
        float effectiveBrightness = EffectiveBrightness;
        _water.Brightness=effectiveBrightness;_water.EnhancedWater=EnhancedWater;_water.RainAtmosphere=RainAtmosphere;_water.EmissiveBoost=EmissiveBoost;_water.PsxVertexSnap=PsxVertexSnap;_water.Draw(camera);DrawTranslucentChunks(camera);
        long t2 = Stopwatch.GetTimestamp();
        if(!camera.Underwater && !camera.InLava && !drawCloudsBeforeWater)_sky.DrawClouds(camera,_world.Time,_world.Seed,_world.Weather.MotionSeconds,_world.OriginX,_world.OriginZ,_fancyGraphics,RainAtmosphere);
        _particles.Draw(camera,_world,effectiveBrightness,RainAtmosphere);
        if(!camera.Underwater && !camera.InLava)_weather.Draw(camera,_world,RainAtmosphere);
        long now=Stopwatch.GetTimestamp();
        float fireflyDt=Math.Clamp((float)Stopwatch.GetElapsedTime(_lastFireflyTicks,now).TotalSeconds,0f,0.1f);
        _lastFireflyTicks=now;
        _fireflies.Update(fireflyDt,_world,camera.Position);
        if(!camera.Underwater && !camera.InLava)_fireflies.Draw(_device,camera);
        long t3 = Stopwatch.GetTimestamp();
        LastWaterMilliseconds = Stopwatch.GetElapsedTime(tWaterStart, t2).TotalMilliseconds;
        LastParticlesMilliseconds = Stopwatch.GetElapsedTime(t0, tWaterStart).TotalMilliseconds + Stopwatch.GetElapsedTime(t2, t3).TotalMilliseconds;
    }
    private void DrawTranslucentChunks(Camera camera)
    {
        bool any = false;
        for (int i = 0; i < VisibleChunks; i++)
            if (_visible[i].HasTranslucent) { any = true; break; }
        if (!any) return;

        var season = _world.Seasons.Current;
        Texture2D terrainTexture = _atlas.Terrain(season, _fancyGraphics);
        Matrix viewProjection = camera.View * camera.Projection(_device.Viewport.AspectRatio);

        _device.BlendState = BlendState.NonPremultiplied;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.PointClamp;
        float effectiveBrightness = EffectiveBrightness;
        FlatLighting.Apply(_terrainEffect, _device, terrainTexture, _world, camera, effectiveBrightness, 0.01f, atmosphere: true, rainAtmosphere: RainAtmosphere);
        if (Fullbright) _terrainEffect.Parameters["OutdoorTintStrength"]?.SetValue(0f);
        _emissiveBoostParam?.SetValue(EmissiveBoost);
        _psxVertexSnapParam?.SetValue(PsxVertexSnap);
        bool useShadows = !Fullbright && ShadowsEnabled && _shadows.ShadowStrength > 0.001f && _shadows.ShadowMap != null && !camera.Underwater && !camera.InLava;
        if (useShadows)
        {
            _lightVpParam?.SetValue(_shadows.LightViewProjection);
            _shadowStrengthParam?.SetValue(_shadows.ShadowStrength);
            _shadowTexelSizeParam?.SetValue(_shadows.TexelSize);
            _shadowPcfModeParam?.SetValue(_fancyGraphics ? 1f : 0f);
            _shadowSunDirParam?.SetValue(_shadows.ShadowSunDirection);
            _shadowMapParam?.SetValue(_shadows.ShadowMap);
            _device.SamplerStates[1] = SamplerState.PointClamp;
            _device.Textures[1] = null;
            _device.Textures[1] = _shadows.ShadowMap;
        }
        else
        {
            _shadowStrengthParam?.SetValue(0f);
        }
        foreach (EffectPass pass in _terrainEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            for (int i = 0; i < VisibleChunks; i++)
            {
                ChunkMesh mesh = _visible[i];
                if (!mesh.HasTranslucent) continue;
                if (_world.IsInfinite) ApplyChunkTransform(mesh, in viewProjection, pass);
                mesh.DrawTranslucent();
            }
        }
        _chunkOffsetParam?.SetValue(Vector3.Zero);
        if (useShadows)
        {
            _shadowMapParam?.SetValue((Texture2D)null);
            _device.Textures[1] = null;
        }
        _shadowStrengthParam?.SetValue(0f);
        _emissiveBoostParam?.SetValue(0f);
        _psxVertexSnapParam?.SetValue(0f);
        _device.BlendState = BlendState.Opaque;
        _device.Textures[0] = null;
        _device.Textures[0] = terrainTexture;
    }
    internal void DrawUnderwater(Camera camera)=>_underwater.Draw(camera);

    private void DrawSelection(BlockHit hit, Camera camera, float miningProgress)
    {
        BoundingBox box = _world.LocalBounds(hit.Cell);
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];int count=_world.BlockBoxes(hit.Cell,boxes);
        _selectionEffect.View = camera.View;
        _selectionEffect.Projection = camera.Projection(_device.Viewport.AspectRatio);
        var atmo = WorldAtmosphere.Evaluate(_world.Time, RainAtmosphere);
        UnderwaterView.Fog(_selectionEffect, camera, in atmo);
        if(Blocks.GlassPane(_world.GetBlock(hit.Cell.X,hit.Cell.Y,hit.Cell.Z)))
        {
            for(int i=0;i<count;i++)DrawSelectionBox(boxes[i],miningProgress);
            return;
        }
        if(count>0){box=boxes[0];for(int i=1;i<count;i++)box=BoundingBox.CreateMerged(box,boxes[i]);}
        DrawSelectionBox(box,miningProgress);
    }
    private void DrawSelectionBox(BoundingBox box,float miningProgress)
    {
        box.Min -= new Vector3(0.003f);
        box.Max += new Vector3(0.003f);
        box.GetCorners(_corners);
        for (int i = 0; i < OutlineEdges.Length; i++)
            _outline[i] = new VertexPositionColor(_corners[OutlineEdges[i]], miningProgress > 0 ? Color.Orange : new Color(25, 30, 35));

        foreach (EffectPass pass in _selectionEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawUserPrimitives(PrimitiveType.LineList, _outline, 0, 12);
        }
    }

    public void Dispose()
    {
        DrainPendingJobs();
        _world.MeshGeometryChanged-=InvalidateCorner;
        foreach (ChunkMesh mesh in _meshes)
            mesh?.Dispose();
        while(_retiring.TryDequeue(out var old))old.Dispose();_retiringBytes=0;
        Array.Clear(_meshes); BufferBytes = VertexCount = 0; GpuChunks = MeshedChunks = 0;
        DisposeCubicSections();
        _terrainEffect.Dispose();
        _selectionEffect.Dispose();
        _items.Dispose();
        _falling.Dispose();
        _water.Dispose();
        _sky.Dispose();
        _shadows.Dispose();
        _particles.Dispose();
        _weather.Dispose();
        _fireflies.Dispose();
        _burning.Dispose();
        _underwater.Dispose();
        _cracks.Dispose();
    }
}
