using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.UI;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Renders both remote multiplayer players and the local player (in F5 third-person) using
// data-driven Blockbench (.bbmodel) geometry, per-cube outfit tinting, equipped armor overlays,
// held 3D blocks / extruded sprites anchored at hand_right, lighting, atmosphere fog, shadows and nametags.
internal sealed class RemotePlayerRenderer : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly TextureAtlas _atlas;
    private readonly Texture2D _pixel;
    private readonly Texture2D _playerTexture;
    private readonly Texture2D[] _armorTextures = new Texture2D[PlayerModels.ArmorStyleCount];
    private readonly AlphaTestEffect _effect;
    private readonly SpriteBatch _sprites;
    private readonly CuboidModelBuilder _builder = new(64, 64);
    private readonly CuboidModelBuilder _shadowBuilder = new(64, 64);
    private readonly CuboidModelBuilder[] _armorBuilders = new CuboidModelBuilder[PlayerModels.ArmorStyleCount];
    private readonly ViewModelGeometry _heldBlockGeom;
    private readonly HeldSpriteMeshes _heldSprites;
    private readonly BoundingFrustum _frustum = new(Matrix.Identity);
    private readonly Dictionary<string, Matrix> _boneScratch = new(16, StringComparer.Ordinal);
    private readonly MobPose _poseScratch = new();
    private DynamicVertexBuffer _buffer;
    private DynamicVertexBuffer _shadowBuffer;
    private DynamicVertexBuffer _heldBuffer;

    private struct HeldDrawItem
    {
        public ViewModelSelection Selection;
        public Matrix World;
        public float Light;
        public float RainMask;
        public bool Hurt;
    }

    private readonly List<HeldDrawItem> _heldQueue = new(8);

    public RemotePlayerRenderer(GraphicsDevice device, ContentManager content = null, TextureAtlas atlas = null)
    {
        _device = device;
        _atlas = atlas;
        _pixel = new Texture2D(device, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _sprites = new SpriteBatch(device);
        for (int i = 0; i < _armorBuilders.Length; i++)
            _armorBuilders[i] = new CuboidModelBuilder(64, 64);

        if (content != null)
        {
            BlockbenchModel pm = PlayerModels.PlayerModel;
            Texture2D pt = content.Load<Texture2D>("Mobs/player");
            if (pt.Width != pm.TextureWidth || pt.Height != pm.TextureHeight)
                throw new ContentLoadException($"Mobs/player.png must be {pm.TextureWidth}x{pm.TextureHeight} to match player.bbmodel.");
            _playerTexture = pt;

            BlockbenchModel am = PlayerModels.ArmorModel;
            for (int i = 0; i < PlayerModels.ArmorStyleCount; i++)
            {
                Texture2D at = content.Load<Texture2D>(PlayerModels.ArmorTextureNames[i]);
                if (at.Width != am.TextureWidth || at.Height != am.TextureHeight)
                    throw new ContentLoadException($"{PlayerModels.ArmorTextureNames[i]}.png must be {am.TextureWidth}x{am.TextureHeight} to match player_armor.bbmodel.");
                _armorTextures[i] = at;
            }
        }
        else
        {
            _playerTexture = _pixel;
            for (int i = 0; i < PlayerModels.ArmorStyleCount; i++)
                _armorTextures[i] = _pixel;
        }

        if (atlas != null)
        {
            _heldBlockGeom = new ViewModelGeometry();
            _heldSprites = new HeldSpriteMeshes(device, atlas);
        }

        _effect = new AlphaTestEffect(device)
        {
            World = Matrix.Identity,
            VertexColorEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
            FogEnabled = true,
            FogColor = WorldRenderer.SkyColor.ToVector3(),
            FogStart = WorldRenderer.FogStart,
            FogEnd = WorldRenderer.FogEnd
        };
    }

    internal static PlayerVisualState FromRemote(RemotePlayerVisual remote, Vector3 localPosition)
    {
        bool walking = (remote.Flags & PlayerPoseFlags.Walking) != 0;
        return new PlayerVisualState(
            Position: localPosition,
            BodyYaw: remote.BodyYaw,
            HeadYaw: remote.Yaw,
            HeadPitch: remote.Pitch,
            WalkPhase: remote.WalkPhase,
            WalkBlend: remote.WalkBlend > 0.001f ? remote.WalkBlend : (walking ? 1f : 0f),
            SprintBlend: 0f,
            AnimTime: remote.AnimTime,
            VerticalSpeed: 0f,
            SwingProgress: remote.SwingPhase,
            Crouching: (remote.Flags & PlayerPoseFlags.Crouching) != 0,
            Grounded: (remote.Flags & PlayerPoseFlags.Grounded) != 0,
            Swimming: (remote.Flags & PlayerPoseFlags.Swimming) != 0,
            Flying: (remote.Flags & PlayerPoseFlags.Flying) != 0,
            RidingBoat: false,
            Hurt: (remote.Flags & PlayerPoseFlags.Hurt) != 0,
            ColorIndex: remote.ColorIndex,
            HeldItem: remote.HeldItem);
    }

    internal static void AppendAvatar(CuboidModelBuilder mesh, RemotePlayerVisual remote, Vector3 localPosition)
    {
        PlayerVisualState state = FromRemote(remote, localPosition);
        PlayerModels.AppendPlayer(mesh, in state);
    }

    internal int ComputeShadowPoseHash(BoundingFrustum lightFrustum, PlayerVisualState? localPlayer, IReadOnlyList<RemotePlayerVisual> remotePlayers, World world)
    {
        int hash = 23;
        int count = 0;
        if (localPlayer.HasValue)
        {
            PlayerVisualState lp = localPlayer.Value;
            var bounds = new BoundingBox(lp.Position + new Vector3(-0.7f, -0.1f, -0.7f), lp.Position + new Vector3(0.7f, 2.0f, 0.7f));
            if (lightFrustum.Intersects(bounds))
            {
                hash = HashState(hash, in lp);
                count++;
            }
        }
        if (remotePlayers != null && world != null)
        {
            for (int i = 0; i < remotePlayers.Count; i++)
            {
                RemotePlayerVisual rv = remotePlayers[i];
                if ((rv.Flags & PlayerPoseFlags.Dead) != 0) continue;
                Vector3 local = world.LocalPosition(rv.Position);
                var bounds = new BoundingBox(local + new Vector3(-0.7f, -0.1f, -0.7f), local + new Vector3(0.7f, 2.0f, 0.7f));
                if (!lightFrustum.Intersects(bounds)) continue;
                PlayerVisualState s = FromRemote(rv, local);
                hash = HashState(hash, in s);
                count++;
            }
        }
        return hash * 31 + count;

        static int HashState(int h, in PlayerVisualState s)
        {
            unchecked
            {
                h = h * 31 + (int)MathF.Round(s.Position.X * 16f);
                h = h * 31 + (int)MathF.Round(s.Position.Y * 16f);
                h = h * 31 + (int)MathF.Round(s.Position.Z * 16f);
                h = h * 31 + (int)MathF.Round(s.BodyYaw * 20f);
                h = h * 31 + (int)MathF.Round(s.HeadPitch * 16f);
                h = h * 31 + (int)MathF.Round(s.WalkPhase * 6f);
                h = h * 31 + (int)MathF.Round(s.SwingProgress * 8f);
                h = h * 31 + (s.Crouching ? 1 : 0) + (s.Swimming ? 2 : 0) + (s.RidingBoat ? 4 : 0);
                h = h * 31 + s.Helmet.Value + s.Chestplate.Value * 3 + s.Leggings.Value * 5 + s.Boots.Value * 7;
                return h;
            }
        }
    }

    internal void DrawShadows(
        Effect shadowEffect,
        EffectPass pass,
        BoundingFrustum lightFrustum,
        PlayerVisualState? localPlayer,
        IReadOnlyList<RemotePlayerVisual> remotePlayers,
        World world)
    {
        _shadowBuilder.Clear();
        bool any = false;
        if (localPlayer.HasValue)
        {
            PlayerVisualState lp = localPlayer.Value;
            var bounds = new BoundingBox(lp.Position + new Vector3(-0.7f, -0.1f, -0.7f), lp.Position + new Vector3(0.7f, 2.0f, 0.7f));
            if (lightFrustum.Intersects(bounds))
            {
                PlayerModels.AppendPlayer(_shadowBuilder, in lp);
                any = true;
            }
        }
        if (remotePlayers != null && world != null)
        {
            for (int i = 0; i < remotePlayers.Count; i++)
            {
                RemotePlayerVisual rv = remotePlayers[i];
                if ((rv.Flags & PlayerPoseFlags.Dead) != 0) continue;
                Vector3 local = world.LocalPosition(rv.Position);
                var bounds = new BoundingBox(local + new Vector3(-0.7f, -0.1f, -0.7f), local + new Vector3(0.7f, 2.0f, 0.7f));
                if (!lightFrustum.Intersects(bounds)) continue;
                PlayerVisualState s = FromRemote(rv, local);
                PlayerModels.AppendPlayer(_shadowBuilder, in s);
                any = true;
            }
        }
        if (!any || _shadowBuilder.Count == 0) return;

        if (_shadowBuffer == null || _shadowBuffer.VertexCount < _shadowBuilder.Count)
        {
            int capacity = 4096;
            while (capacity < _shadowBuilder.Count) capacity *= 2;
            _shadowBuffer?.Dispose();
            _shadowBuffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
        }
        _shadowBuffer.SetData(_shadowBuilder.Vertices, 0, _shadowBuilder.Count, SetDataOptions.Discard);
        _device.SetVertexBuffer(_shadowBuffer);
        shadowEffect.Parameters["ChunkOffset"].SetValue(Vector3.Zero);
        shadowEffect.Parameters["Texture"].SetValue(_playerTexture);
        pass.Apply();
        _device.DrawPrimitives(PrimitiveType.TriangleList, 0, _shadowBuilder.Count / 3);
    }

    public void DrawLocalPlayer(Camera camera, in PlayerVisualState local, World world, float brightness, bool rainAtmosphere = true)
    {
        if (world == null) return;
        Viewport viewport = _device.Viewport;
        Matrix view = camera.View;
        Matrix projection = camera.Projection(viewport.AspectRatio);
        var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];

        try
        {
            ResetBuilders();
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.World = Matrix.Identity;
            _effect.View = view;
            _effect.Projection = projection;
            UnderwaterView.Fog(_effect, camera, in atmo);

            AppendStyledPlayer(in local, world, brightness, in atmo);
            FlushPlayerAndArmor();
            FlushHeldItems(view, projection, in atmo, camera);
        }
        finally
        {
            _effect.World = Matrix.Identity;
            _effect.DiffuseColor = Vector3.One;
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null;
            _device.Textures[0] = texture;
        }
    }

    public void Draw(Camera camera, IReadOnlyList<RemotePlayerVisual> players, World world, float brightness, Viewport viewport, bool drawLabels = true, bool rainAtmosphere = true)
    {
        if (players == null || players.Count == 0 || world == null) return;
        Matrix view = camera.View;
        Matrix projection = camera.Projection(viewport.AspectRatio);
        _frustum.Matrix = view * projection;
        var atmo = WorldAtmosphere.Evaluate(world.Time, rainAtmosphere);

        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];

        try
        {
            ResetBuilders();
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _effect.World = Matrix.Identity;
            _effect.View = view;
            _effect.Projection = projection;
            UnderwaterView.Fog(_effect, camera, in atmo);

            for (int i = 0; i < players.Count; i++)
            {
                RemotePlayerVisual remote = players[i];
                if ((remote.Flags & PlayerPoseFlags.Dead) != 0) continue;
                Vector3 local = world.LocalPosition(remote.Position);
                var bounds = new BoundingBox(local + new Vector3(-0.7f, -0.1f, -0.7f), local + new Vector3(0.7f, 2.0f, 0.7f));
                if (!_frustum.Intersects(bounds)) continue;
                PlayerVisualState state = FromRemote(remote, local);
                AppendStyledPlayer(in state, world, brightness, in atmo);
            }

            FlushPlayerAndArmor();
            FlushHeldItems(view, projection, in atmo, camera);

            if (drawLabels) DrawNameTags(players, world, camera, view, projection, viewport, in atmo);
        }
        finally
        {
            _effect.World = Matrix.Identity;
            _effect.DiffuseColor = Vector3.One;
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null;
            _device.Textures[0] = texture;
        }
    }

    private void ResetBuilders()
    {
        _builder.Clear();
        for (int i = 0; i < _armorBuilders.Length; i++)
            _armorBuilders[i].Clear();
        _heldQueue.Clear();
    }

    private void AppendStyledPlayer(in PlayerVisualState state, World world, float brightness, in WorldAtmosphere atmo)
    {
        PlayerAnimator.PopulatePose(in state, _poseScratch);
        _boneScratch.Clear();

        int start = _builder.Count;
        PlayerModels.AppendPlayer(_builder, in state, _boneScratch, _poseScratch);

        Vector3 samplePos = state.Position + Vector3.Up * 0.9f;
        float light = BlockLighting.Visibility(world.Lighting.ForRendering(samplePos), brightness);
        float rainMask = atmo.OutdoorRainMask(world, samplePos);
        Shade(_builder, start, light, rainMask, in atmo);

        AppendArmor(in state, ArmorSlot.Helmet, state.Helmet, light, rainMask, in atmo);
        AppendArmor(in state, ArmorSlot.Chestplate, state.Chestplate, light, rainMask, in atmo);
        AppendArmor(in state, ArmorSlot.Leggings, state.Leggings, light, rainMask, in atmo);
        AppendArmor(in state, ArmorSlot.Boots, state.Boots, light, rainMask, in atmo);
        AppendArmor(in state, ArmorSlot.Face, state.Face, light, rainMask, in atmo);

        if (_atlas != null && state.HeldItem.Value != 0 && _boneScratch.TryGetValue("hand_right", out Matrix handBone))
        {
            ViewModelSelection sel = ViewModelSelection.SelectItem(GameState.Playing, false, state.HeldItem);
            if (sel.Kind is ViewModelKind.Cube or ViewModelKind.Sprite or ViewModelKind.Plant)
            {
                Vector3 handOrigin = PlayerModels.PlayerModel.BonesByName["hand_right"].Origin * BlockbenchModel.UnitScale;
                Matrix handWorld = Matrix.CreateTranslation(handOrigin) * handBone;
                _heldQueue.Add(new HeldDrawItem
                {
                    Selection = sel,
                    World = handWorld,
                    Light = light,
                    RainMask = rainMask,
                    Hurt = state.Hurt
                });
            }
        }
    }

    private void AppendArmor(in PlayerVisualState state, ArmorSlot slot, ItemId item, float light, float rainMask, in WorldAtmosphere atmo)
    {
        if (!PlayerModels.TryGetArmorStyleIndex(item, out int style)) return;
        CuboidModelBuilder ab = _armorBuilders[style];
        int start = ab.Count;
        PlayerModels.AppendArmorSlot(ab, in state, slot, _poseScratch);
        Shade(ab, start, light, rainMask, in atmo);
    }

    private static void Shade(CuboidModelBuilder mesh, int start, float light, float rainMask, in WorldAtmosphere atmo)
    {
        if (light == 1f && rainMask <= 0.001f) return;
        for (int v = start; v < mesh.Count; v++)
            mesh.Vertices[v].Color = atmo.ApplyEntityLight(mesh.Vertices[v].Color, light, rainMask);
    }

    public void DrawInventoryPreview(Rectangle bounds, in PlayerVisualState baseState, Microsoft.Xna.Framework.Input.MouseState mouse, Viewport fullViewport)
    {
        Rectangle clipped = Rectangle.Intersect(bounds, fullViewport.Bounds);
        if (clipped.Width < 8 || clipped.Height < 8) return;

        Viewport prevViewport = _device.Viewport;
        BlendState blend = _device.BlendState;
        DepthStencilState depth = _device.DepthStencilState;
        RasterizerState raster = _device.RasterizerState;
        SamplerState sampler = _device.SamplerStates[0];
        Texture texture = _device.Textures[0];
        bool prevFog = _effect.FogEnabled;

        try
        {
            float dx = (mouse.X - bounds.Center.X) / Math.Max(40f, bounds.Width * 2.2f);
            float dy = (mouse.Y - (bounds.Y + bounds.Height * 0.25f)) / Math.Max(40f, bounds.Height * 1.4f);
            float headYaw = Math.Clamp(dx, -0.75f, 0.75f);
            float headPitch = Math.Clamp(dy, -0.45f, 0.45f);
            float bodyYaw = headYaw * 0.45f;

            // Player model front faces -Z; rotate by PI so the player faces +Z toward the UI camera.
            var state = baseState with
            {
                Position = Vector3.Zero,
                BodyYaw = MathHelper.Pi - bodyYaw,
                HeadYaw = MathHelper.Pi - headYaw,
                HeadPitch = headPitch,
                WalkPhase = 0f,
                WalkBlend = 0f,
                SprintBlend = 0f,
                SwingProgress = 0f,
                Crouching = false,
                Grounded = true,
                Swimming = false,
                Flying = false,
                RidingBoat = false,
                Hurt = false,
                HeldItem = default,
            };

            ResetBuilders();
            PlayerAnimator.PopulatePose(in state, _poseScratch);
            _boneScratch.Clear();
            PlayerModels.AppendPlayer(_builder, in state, _boneScratch, _poseScratch);
            AppendArmorPreview(in state, ArmorSlot.Helmet, state.Helmet);
            AppendArmorPreview(in state, ArmorSlot.Chestplate, state.Chestplate);
            AppendArmorPreview(in state, ArmorSlot.Leggings, state.Leggings);
            AppendArmorPreview(in state, ArmorSlot.Boots, state.Boots);
            AppendArmorPreview(in state, ArmorSlot.Face, state.Face);

            _device.Viewport = new Viewport(clipped);
            _device.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullCounterClockwise;
            _device.SamplerStates[0] = SamplerState.PointClamp;

            float aspect = (float)clipped.Width / clipped.Height;
            _effect.FogEnabled = false;
            _effect.World = Matrix.Identity;
            _effect.View = Matrix.CreateLookAt(new Vector3(0f, 0.98f, 3.65f), new Vector3(0f, 0.92f, 0f), Vector3.Up);
            _effect.Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(33f), aspect, 0.5f, 16f);
            _effect.DiffuseColor = Vector3.One;

            FlushPlayerAndArmor();
        }
        finally
        {
            _effect.FogEnabled = prevFog;
            _effect.World = Matrix.Identity;
            _effect.DiffuseColor = Vector3.One;
            _device.Viewport = prevViewport;
            _device.BlendState = blend;
            _device.DepthStencilState = depth;
            _device.RasterizerState = raster;
            _device.SamplerStates[0] = sampler;
            _device.Textures[0] = null;
            _device.Textures[0] = texture;
        }
    }

    private void AppendArmorPreview(in PlayerVisualState state, ArmorSlot slot, ItemId item)
    {
        if (!PlayerModels.TryGetArmorStyleIndex(item, out int style)) return;
        PlayerModels.AppendArmorSlot(_armorBuilders[style], in state, slot, _poseScratch);
    }

    private void FlushPlayerAndArmor()
    {
        _effect.World = Matrix.Identity;
        _effect.DiffuseColor = Vector3.One;
        DrawBatch(_builder, _playerTexture);
        for (int i = 0; i < _armorBuilders.Length; i++)
            DrawBatch(_armorBuilders[i], _armorTextures[i]);
    }

    private void DrawBatch(CuboidModelBuilder mesh, Texture2D texture)
    {
        if (mesh.Count == 0) return;
        EnsureBuffer(ref _buffer, mesh.Count, 4096);
        _buffer.SetData(mesh.Vertices, 0, mesh.Count, SetDataOptions.Discard);
        _device.SetVertexBuffer(_buffer);
        _effect.Texture = texture;
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawPrimitives(PrimitiveType.TriangleList, 0, mesh.Count / 3);
        }
    }

    private void FlushHeldItems(Matrix view, Matrix projection, in WorldAtmosphere atmo, Camera camera)
    {
        if (_heldQueue.Count == 0 || _atlas == null) return;
        _effect.View = view;
        _effect.Projection = projection;
        UnderwaterView.Fog(_effect, camera, in atmo);

        for (int i = 0; i < _heldQueue.Count; i++)
        {
            HeldDrawItem item = _heldQueue[i];
            bool isCube = item.Selection.Kind == ViewModelKind.Cube;
            Color tint = item.Hurt ? new Color(255, 95, 95) : Color.White;
            Color lit = atmo.ApplyEntityLight(tint, item.Light, item.RainMask);
            _effect.DiffuseColor = lit.ToVector3();

            if (isCube)
            {
                _heldBlockGeom.Build(item.Selection);
                int count = _heldBlockGeom.VertexCount;
                if (count == 0) continue;
                var prepared = TextureBatches.Prepare(_heldBlockGeom.Vertices, count, _heldBlockGeom.TexturePages);
                EnsureBuffer(ref _heldBuffer, count, 1024);
                _heldBuffer.SetData(prepared.Vertices, 0, count, SetDataOptions.Discard);
                _device.SetVertexBuffer(_heldBuffer);
                // Orient 3D block cleanly seated in the fist (front-downward diagonal showcase angle).
                _effect.World = Matrix.CreateScale(0.29f)
                    * Matrix.CreateRotationX(-0.35f)
                    * Matrix.CreateRotationY(0.78f)
                    * Matrix.CreateTranslation(0.02f, -0.05f, -0.14f)
                    * item.World;
                foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
                {
                    foreach (var batch in prepared.Batches)
                    {
                        _effect.Texture = _atlas.TerrainPage(batch.Page);
                        pass.Apply();
                        _device.Textures[0] = _effect.Texture;
                        _device.DrawPrimitives(PrimitiveType.TriangleList, batch.Start, batch.Count / 3);
                    }
                }
            }
            else
            {
                var mesh = _heldSprites.Get(item.Selection);
                int count = mesh.Vertices.Length;
                if (count == 0) continue;
                EnsureBuffer(ref _heldBuffer, count, 1024);
                _heldBuffer.SetData(mesh.Vertices, 0, count, SetDataOptions.Discard);
                _device.SetVertexBuffer(_heldBuffer);
                ItemDefinition def = Items.Get(item.Selection.Item);
                bool isTool = def.Tool != ToolKind.None;
                float scale = isTool ? 0.62f : 0.44f;
                // HeldSpriteMeshes places the handle at ~(0.85, 0.16, -0.03125) and tip toward (-X, +Y).
                // Rotating Y by -pi/2 aims the blade cleanly forward (-Z) and upward (+Y) in the right hand;
                // a slight outward cant makes the blade readable from front, back, and side angles.
                _effect.World = Matrix.CreateTranslation(-0.85f, -0.16f, 0.03125f)
                    * Matrix.CreateScale(scale)
                    * Matrix.CreateRotationY(-MathHelper.PiOver2 + 0.22f)
                    * Matrix.CreateRotationX(-0.35f)
                    * Matrix.CreateTranslation(0f, -0.02f, -0.025f)
                    * item.World;
                _effect.Texture = mesh.Texture;
                foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.Textures[0] = mesh.Texture;
                    _device.DrawPrimitives(PrimitiveType.TriangleList, 0, count / 3);
                }
            }
        }
        _effect.World = Matrix.Identity;
        _effect.DiffuseColor = Vector3.One;
    }

    private void EnsureBuffer(ref DynamicVertexBuffer buffer, int needed, int minCapacity)
    {
        if (buffer != null && buffer.VertexCount >= needed) return;
        int capacity = minCapacity;
        while (capacity < needed) capacity *= 2;
        buffer?.Dispose();
        buffer = new DynamicVertexBuffer(_device, typeof(VertexPositionColorTexture), capacity, BufferUsage.WriteOnly);
    }

    private void DrawNameTags(IReadOnlyList<RemotePlayerVisual> players, World world, Camera camera, Matrix view, Matrix projection, Viewport viewport, in WorldAtmosphere atmo)
    {
        int scale = Math.Max(1, Math.Min(2, ClassicHudLayout.Scale(viewport)));
        bool begun = false;
        for (int i = 0; i < players.Count; i++)
        {
            RemotePlayerVisual remote = players[i];
            if ((remote.Flags & PlayerPoseFlags.Dead) != 0 || string.IsNullOrEmpty(remote.Name)) continue;
            Vector3 local = world.LocalPosition(remote.Position);
            float maxDistance = MathF.Min(64f, camera.InLava ? 2.5f : camera.Underwater ? 24f : atmo.FogEnd(camera));
            if (Vector3.DistanceSquared(local, camera.ViewPosition) > maxDistance * maxDistance) continue;
            Vector3 anchor = local + Vector3.Up * (((remote.Flags & PlayerPoseFlags.Crouching) != 0 ? 1.98f : 2.16f));
            Vector3 projected = viewport.Project(anchor, projection, view, Matrix.Identity);
            if (projected.Z <= 0f || projected.Z >= 1f) continue;

            if (!begun)
            {
                _sprites.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
                begun = true;
            }
            int textW = Math.Max(0, remote.Name.Length * 6 - 1) * scale;
            int textH = 7 * scale;
            int padX = 3 * scale, padY = 2 * scale;
            int x = (int)MathF.Round(projected.X) - textW / 2;
            int y = (int)MathF.Round(projected.Y) - textH - padY;
            _sprites.Draw(_pixel, new Rectangle(x - padX, y - padY, textW + padX * 2, textH + padY * 2), Color.Black * 0.65f);
            PixelFont.Draw(_sprites, _pixel, remote.Name, x, y, scale, Color.White);
        }
        if (begun) _sprites.End();
    }

    public void Dispose()
    {
        _buffer?.Dispose();
        _shadowBuffer?.Dispose();
        _heldBuffer?.Dispose();
        _effect.Dispose();
        _sprites.Dispose();
        _pixel.Dispose();
    }
}
