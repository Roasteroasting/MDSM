using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Networking;
using MDSM.Worlds;

namespace MDSM.Rendering;

internal sealed class ShadowMapRenderer : IDisposable
{
    private const float ShadowRadius = 64f;
    private const float ShadowNear = 1f;
    private const float ShadowFar = 260f;
    private const float LightDistance = 130f;
    private const double DepthSnapStep = 4.0;

    private readonly GraphicsDevice _device;
    private readonly Effect _effect;
    private readonly EffectParameter _lightVpParam;
    private readonly EffectParameter _chunkOffsetParam;
    private readonly EffectParameter _alphaCutoffParam;
    private readonly EffectParameter _textureParam;
    private readonly BoundingFrustum _lightFrustum = new(Matrix.Identity);

    private RenderTarget2D _shadowTarget;
    private int _resolution;
    private Matrix _lightViewProjection = Matrix.Identity;
    private long _lastSnapX, _lastSnapY, _lastSnapZ;
    private int _lastSunStep = int.MinValue;
    private long _lastOriginX = long.MinValue, _lastOriginZ;
    private int _lastRevisionHash;
    private int _lastCloseRevHash;
    private int _lastMobHash;
    private long _lastMobShadowTicks;
    private long _lastStreamShadowTicks;
    private double _lastAnchorX, _lastAnchorY, _lastAnchorZ;
    private int _lastPlayerHash;
    private int _lastVisibleCount;
    private bool _lastFancy;
    private SeasonProfile _lastSeason = SeasonProfile.Summer;
    private bool _valid;

    public bool SupportsShadows => _device.GraphicsProfile == GraphicsProfile.HiDef;
    public RenderTarget2D ShadowMap => _shadowTarget;
    public Matrix LightViewProjection => _lightViewProjection;
    public Vector3 ShadowSunDirection { get; private set; } = Vector3.Up;
    public float TexelSize => _resolution > 0 ? 1f / _resolution : 1f / 2048f;
    public float ShadowStrength { get; private set; }
    public bool RenderedLastFrame { get; private set; }

    public ShadowMapRenderer(GraphicsDevice device, Effect shadowDepthEffect)
    {
        _device = device;
        _effect = shadowDepthEffect.Clone();
        _lightVpParam = _effect.Parameters["LightViewProjection"];
        _chunkOffsetParam = _effect.Parameters["ChunkOffset"];
        _alphaCutoffParam = _effect.Parameters["AlphaCutoff"];
        _textureParam = _effect.Parameters["Texture"];
    }

    public void Render(
        World world,
        Camera camera,
        TextureAtlas atlas,
        ChunkMesh[] meshes,
        ChunkRegion region,
        in WorldAtmosphere atmosphere,
        bool enabled,
        bool fancy,
        PassiveMobRenderer mobs = null,
        PassiveMobPopulation passive = null,
        HostilePopulation hostiles = null,
        RemotePlayerRenderer playerRenderer = null,
        PlayerVisualState? localPlayer = null,
        IReadOnlyList<RemotePlayerVisual> remotePlayers = null,
        IReadOnlyCollection<ChunkMesh> sectionMeshes = null)
    {
        RenderedLastFrame = false;
        ShadowStrength = 0f;

        if (!enabled || !SupportsShadows)
        {
            if (!enabled) ReleaseTarget();
            return;
        }
        if (camera.Underwater || camera.InLava || atmosphere.SunDirection.Y <= 0.04f || atmosphere.RainCover >= 0.98f)
        {
            return;
        }

        int desiredRes = fancy ? 2048 : 1024;
        EnsureTarget(desiredRes);

        Vector3 rawSun = atmosphere.SunDirection;
        if (rawSun.LengthSquared() < 1e-6f) return;
        rawSun.Normalize();

        float elevFade = Math.Clamp((rawSun.Y - 0.04f) / 0.18f, 0f, 1f);
        float rainFade = 1f - Math.Clamp(atmosphere.RainCover / 0.98f, 0f, 1f);
        ShadowStrength = elevFade * rainFade * atmosphere.SunShadowScale;
        if (ShadowStrength <= 0.001f) return;

        // Quantize orbital phase directly in 0.5° steps (1/720) so seasonal Z tilt is preserved with temporal stability.
        int sunStep = (int)Math.Round(world.Time.Phase * 720.0);
        sunStep = ((sunStep % 720) + 720) % 720;
        double qPhase = sunStep / 720.0;
        SeasonProfile seasonProfile = world.Time.ActiveSeason;
        Vector3 sunDir = Vector3.Normalize(WorldTime.Direction(qPhase, seasonProfile));
        ShadowSunDirection = sunDir;

        // Constant per-season up vector strictly bounded away from collinearity all day long.
        Vector3 up = seasonProfile is SeasonProfile.Summer or SeasonProfile.Spring ? Vector3.Forward : Vector3.Up;
        Matrix lightViewBase = Matrix.CreateLookAt(sunDir * LightDistance, Vector3.Zero, up);
        Matrix lightProj = Matrix.CreateOrthographic(ShadowRadius * 2f, ShadowRadius * 2f, ShadowNear, ShadowFar);
        double worldUnitsPerTexel = (2.0 * ShadowRadius) / _resolution;

        // Center shadow frustum on camera.Position so pure yaw/pitch panning never invalidates the shadow cache.
        Vector3 focus = camera.Position;

        // Anchor texel snapping strictly in light-view space using double-precision world-absolute coordinates.
        var lightRight = new Vector3(lightViewBase.M11, lightViewBase.M21, lightViewBase.M31);
        var lightUp = new Vector3(lightViewBase.M12, lightViewBase.M22, lightViewBase.M32);
        // 2-block texel-aligned horizontal snapping (exact integer multiple of worldUnitsPerTexel so
        // edges never swim or shimmer) — reduces movement rebuilds dramatically while keeping camera pan at 0.
        int snapTexelStep = _resolution >= 2048 ? 32 : 16;
        double absX = (double)world.OriginX + focus.X;
        double absY = focus.Y;
        double absZ = (double)world.OriginZ + focus.Z;
        double projX = absX * lightRight.X + absY * lightRight.Y + absZ * lightRight.Z;
        double projY = absX * lightUp.X + absY * lightUp.Y + absZ * lightUp.Z;
        double projZ = absX * sunDir.X + absY * sunDir.Y + absZ * sunDir.Z;
        long rawSnapX = (long)Math.Floor(projX / worldUnitsPerTexel);
        long rawSnapY = (long)Math.Floor(projY / worldUnitsPerTexel);
        long snapX = (rawSnapX >= 0 ? rawSnapX / snapTexelStep : (rawSnapX - snapTexelStep + 1) / snapTexelStep) * snapTexelStep;
        long snapY = (rawSnapY >= 0 ? rawSnapY / snapTexelStep : (rawSnapY - snapTexelStep + 1) / snapTexelStep) * snapTexelStep;
        long snapZ = (long)Math.Floor(projZ / DepthSnapStep);

        Vector3 snappedCenter = focus
            + lightRight * (float)(snapX * worldUnitsPerTexel - projX)
            + lightUp * (float)(snapY * worldUnitsPerTexel - projY)
            + sunDir * (float)(snapZ * DepthSnapStep - projZ);

        Matrix lightView = Matrix.CreateLookAt(snappedCenter + sunDir * LightDistance, snappedCenter, up);
        Matrix lightVp = lightView * lightProj;
        _lightFrustum.Matrix = lightVp;

        // Compute fast revision checksums ONLY over shadow-casting meshes inside _lightFrustum.
        // Separate close meshes (<= 24 blocks, immediate edit response) from far streaming meshes (debounced).
        int revHash = 17;
        int closeRevHash = 17;
        int meshCount = 0;
        if (world.IsInfinite && sectionMeshes != null)
        {
            foreach (var m in sectionMeshes)
            {
                if (!m.HasShadowGeometry || m.SectionCoord.Value.BlockY < -32) continue;
                var rel = m.RelativeBounds(world.OriginX, world.OriginZ);
                if (!_lightFrustum.Intersects(rel)) continue;
                int scHash = m.SectionCoord.Value.GetHashCode();
                int mRev = m.UploadedRevision;
                revHash = revHash * 31 + scHash;
                revHash = revHash * 31 + mRev;
                meshCount++;
                Vector3 center = (rel.Min + rel.Max) * 0.5f;
                if (Vector3.DistanceSquared(center, focus) <= 24f * 24f)
                {
                    closeRevHash = closeRevHash * 31 + scHash;
                    closeRevHash = closeRevHash * 31 + mRev;
                }
            }
            if (meshCount == 0 && camera.Position.Y < -32f) return;
        }
        else
        {
            foreach (int index in region.Indices)
            {
                ChunkMesh m = meshes[index];
                if (m == null || !m.HasShadowGeometry) continue;
                revHash = revHash * 31 + m.Chunk.Slot;
                revHash = revHash * 31 + m.UploadedRevision;
                closeRevHash = closeRevHash * 31 + m.Chunk.Slot;
                closeRevHash = closeRevHash * 31 + m.UploadedRevision;
                meshCount++;
            }
        }

        int mobHash = mobs != null ? mobs.ComputeShadowPoseHash(_lightFrustum, camera.Position, passive, hostiles) : 0;
        int playerHash = playerRenderer != null ? playerRenderer.ComputeShadowPoseHash(_lightFrustum, localPlayer, remotePlayers, world) : 0;

        bool urgentChanged = !_valid
            || sunStep != _lastSunStep
            || world.OriginX != _lastOriginX
            || world.OriginZ != _lastOriginZ
            || playerHash != _lastPlayerHash
            || fancy != _lastFancy
            || seasonProfile != _lastSeason
            || desiredRes != _resolution
            || (!world.IsInfinite && revHash != _lastRevisionHash);

        long nowTicks = Stopwatch.GetTimestamp();
        bool closeEdit = world.IsInfinite && closeRevHash != _lastCloseRevHash;
        bool streamChanged = revHash != _lastRevisionHash || meshCount != _lastVisibleCount || closeEdit;
        bool snapMoved = snapX != _lastSnapX || snapY != _lastSnapY || snapZ != _lastSnapZ;
        double moveDistSq = (absX - _lastAnchorX) * (absX - _lastAnchorX)
            + (absY - _lastAnchorY) * (absY - _lastAnchorY)
            + (absZ - _lastAnchorZ) * (absZ - _lastAnchorZ);
        long streamCooldownMs = moveDistSq > 64.0 ? 250 : 500;
        bool streamThrottleReady = (nowTicks - _lastStreamShadowTicks) >= Stopwatch.Frequency * streamCooldownMs / 1000;
        bool mobChanged = mobHash != _lastMobHash;
        bool mobThrottleReady = (nowTicks - _lastMobShadowTicks) >= Stopwatch.Frequency * 80 / 1000;

        // Immediate rebuild on urgent changes (or close edits when not streaming-flooded).
        // Debounce streaming-only geometry/snap churn to at most 2–4 Hz so streaming never triggers 100/s rebuilds.
        bool rebuildForCloseEdit = closeEdit && (moveDistSq < 1.0 || streamThrottleReady);
        bool rebuildForStream = (streamChanged || snapMoved) && streamThrottleReady;
        bool rebuildForMob = mobChanged && mobThrottleReady;
        if (!urgentChanged && !rebuildForCloseEdit && !rebuildForStream && !rebuildForMob)
        {
            return;
        }

        _lightViewProjection = lightVp;
        _lastSnapX = snapX;
        _lastSnapY = snapY;
        _lastSnapZ = snapZ;
        _lastSunStep = sunStep;
        _lastOriginX = world.OriginX;
        _lastOriginZ = world.OriginZ;
        _lastRevisionHash = revHash;
        _lastCloseRevHash = closeRevHash;
        _lastMobHash = mobHash;
        _lastMobShadowTicks = nowTicks;
        if (urgentChanged || rebuildForStream || rebuildForCloseEdit)
        {
            _lastStreamShadowTicks = nowTicks;
            _lastAnchorX = absX;
            _lastAnchorY = absY;
            _lastAnchorZ = absZ;
        }
        _lastPlayerHash = playerHash;
        _lastVisibleCount = meshCount;
        _lastFancy = fancy;
        _lastSeason = seasonProfile;
        _valid = true;
        RenderedLastFrame = true;

        var prevTargets = _device.GetRenderTargets();
        BlendState prevBlend = _device.BlendState;
        DepthStencilState prevDepth = _device.DepthStencilState;
        RasterizerState prevRaster = _device.RasterizerState;
        SamplerState prevSampler = _device.SamplerStates[0];
        Texture prevTex0 = _device.Textures[0];
        Texture prevTex1 = _device.Textures[1];
        Texture prevTex2 = _device.Textures[2];

        try
        {
            _device.Textures[0] = null;
            _device.Textures[1] = null;
            _device.Textures[2] = null;

            _device.SetRenderTarget(_shadowTarget);
            _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.White, 1f, 0);

            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;

            Season season = world.Seasons.Current;
            Texture2D terrainTexture = atlas.Terrain(season, fancy);
            _lightVpParam.SetValue(lightVp);
            _alphaCutoffParam.SetValue(0.5f);
            _textureParam.SetValue(terrainTexture);
            _chunkOffsetParam.SetValue(Vector3.Zero);
            _device.Textures[0] = null;
            _device.Textures[0] = terrainTexture;

            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                int boundPage = 0;

                if (world.IsInfinite && sectionMeshes != null)
                {
                    foreach (ChunkMesh mesh in sectionMeshes)
                    {
                        if (!mesh.HasShadowGeometry || mesh.SectionCoord.Value.BlockY < -32) continue;
                        if (!_lightFrustum.Intersects(mesh.RelativeBounds(world.OriginX, world.OriginZ))) continue;

                        var offset = new Vector3(mesh.OriginX - world.OriginX, 0f, mesh.OriginZ - world.OriginZ);
                        _chunkOffsetParam.SetValue(offset);
                        pass.Apply();

                        if (mesh.ShadowSinglePageZero)
                        {
                            if (boundPage != 0)
                            {
                                _textureParam.SetValue(terrainTexture);
                                boundPage = 0;
                                pass.Apply();
                            }
                            mesh.DrawShadowSinglePage0();
                        }
                        else
                        {
                            mesh.BindVertexBuffer();
                            ReadOnlySpan<TextureBatch> batches = mesh.ShadowBatches;
                            for (int bi = 0; bi < batches.Length; bi++)
                            {
                                ref readonly TextureBatch batch = ref batches[bi];
                                if (batch.Page != boundPage)
                                {
                                    _textureParam.SetValue(atlas.TerrainPage(batch.Page, season, fancy));
                                    pass.Apply();
                                    boundPage = batch.Page;
                                }
                                _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3);
                            }
                        }
                    }
                }
                else
                {
                    foreach (int index in region.Indices)
                    {
                        ChunkMesh mesh = meshes[index];
                        if (mesh == null || !mesh.HasShadowGeometry) continue;
                        if (!_lightFrustum.Intersects(mesh.Bounds)) continue;

                        if (mesh.ShadowSinglePageZero)
                        {
                            if (boundPage != 0)
                            {
                                _textureParam.SetValue(terrainTexture);
                                boundPage = 0;
                                pass.Apply();
                            }
                            mesh.DrawShadowSinglePage0();
                        }
                        else
                        {
                            mesh.BindVertexBuffer();
                            ReadOnlySpan<TextureBatch> batches = mesh.ShadowBatches;
                            for (int bi = 0; bi < batches.Length; bi++)
                            {
                                ref readonly TextureBatch batch = ref batches[bi];
                                if (batch.Page != boundPage)
                                {
                                    _textureParam.SetValue(atlas.TerrainPage(batch.Page, season, fancy));
                                    pass.Apply();
                                    boundPage = batch.Page;
                                }
                                _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3);
                            }
                        }
                    }
                }

                if (boundPage != 0)
                {
                    _textureParam.SetValue(terrainTexture);
                    pass.Apply();
                }

                if (mobs != null)
                {
                    mobs.DrawShadows(_effect, pass, _lightFrustum, camera.Position, passive, hostiles);
                    _textureParam.SetValue(terrainTexture);
                    _chunkOffsetParam.SetValue(Vector3.Zero);
                    pass.Apply();
                }

                if (playerRenderer != null && (localPlayer.HasValue || (remotePlayers != null && remotePlayers.Count > 0)))
                {
                    playerRenderer.DrawShadows(_effect, pass, _lightFrustum, localPlayer, remotePlayers, world);
                    _textureParam.SetValue(terrainTexture);
                    _chunkOffsetParam.SetValue(Vector3.Zero);
                    pass.Apply();
                }
            }
        }
        finally
        {
            _device.Textures[0] = null;
            _device.Textures[1] = null;
            _device.Textures[2] = null;
            _device.SetRenderTargets(prevTargets);
            _device.BlendState = prevBlend;
            _device.DepthStencilState = prevDepth;
            _device.RasterizerState = prevRaster;
            _device.SamplerStates[0] = prevSampler;
            _device.Textures[0] = prevTex0;
            _device.Textures[1] = prevTex1;
            _device.Textures[2] = prevTex2;
        }
    }

    private void EnsureTarget(int resolution)
    {
        if (_shadowTarget != null && !_shadowTarget.IsDisposed && _resolution == resolution) return;
        _shadowTarget?.Dispose();
        _resolution = resolution;
        _shadowTarget = new RenderTarget2D(_device, resolution, resolution, false, SurfaceFormat.Single, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
        _valid = false;
    }

    private void ReleaseTarget()
    {
        if (_shadowTarget == null) return;
        _shadowTarget.Dispose();
        _shadowTarget = null;
        _resolution = 0;
        _valid = false;
    }

    public void Dispose()
    {
        _shadowTarget?.Dispose();
        _shadowTarget = null;
        _resolution = 0;
        _effect.Dispose();
    }
}
