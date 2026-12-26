using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace MDSM.Rendering;

internal readonly record struct BlockbenchFaceUv(float U1, float V1, float U2, float V2);

internal readonly record struct BlockbenchFaceUvs(
    BlockbenchFaceUv? North = null,
    BlockbenchFaceUv? South = null,
    BlockbenchFaceUv? East = null,
    BlockbenchFaceUv? West = null,
    BlockbenchFaceUv? Up = null,
    BlockbenchFaceUv? Down = null);

internal sealed class BlockbenchCube
{
    public string Uuid { get; }
    public string Name { get; }
    public Vector3 From { get; }
    public Vector3 To { get; }
    public Vector3 Origin { get; }
    public Vector3 RotationDegrees { get; }
    public float Inflate { get; }
    public bool BoxUv { get; }
    public Vector2 UvOffset { get; }
    public BlockbenchFaceUvs? Faces { get; }
    public bool Visibility { get; }

    public Vector3 RawSizeUnits => To - From;

    // Precomputed model-space transforms eliminating per-cube per-frame math during EmitBone.
    internal readonly Vector3 MinScaled;
    internal readonly Vector3 MaxScaled;
    internal readonly Vector3 OriginScaled;
    internal readonly bool HasRotation;
    internal readonly Matrix LocalRotationMatrix;
    internal readonly Matrix LocalTransformMatrix;

    public BlockbenchCube(
        string uuid,
        string name,
        Vector3 from,
        Vector3 to,
        Vector3 origin,
        Vector3 rotationDegrees,
        float inflate,
        bool boxUv,
        Vector2 uvOffset,
        BlockbenchFaceUvs? faces,
        bool visibility)
    {
        Uuid = uuid;
        Name = name;
        From = from;
        To = to;
        Origin = origin;
        RotationDegrees = rotationDegrees;
        Inflate = inflate;
        BoxUv = boxUv;
        UvOffset = uvOffset;
        Faces = faces;
        Visibility = visibility;

        Vector3 inflateVec = new(inflate);
        MinScaled = (from - inflateVec) * BlockbenchModel.UnitScale;
        MaxScaled = (to + inflateVec) * BlockbenchModel.UnitScale;
        OriginScaled = origin * BlockbenchModel.UnitScale;
        HasRotation = rotationDegrees != Vector3.Zero;
        if (HasRotation)
        {
            LocalRotationMatrix = BlockbenchModel.CreateEulerXyz(rotationDegrees * (MathF.PI / 180f));
            LocalTransformMatrix = Matrix.CreateTranslation(-OriginScaled) * LocalRotationMatrix * Matrix.CreateTranslation(OriginScaled);
        }
        else
        {
            LocalRotationMatrix = Matrix.Identity;
            LocalTransformMatrix = Matrix.Identity;
        }
    }
}

internal sealed class BlockbenchBone
{
    public string Uuid { get; }
    public string Name { get; }
    public Vector3 Origin { get; }
    public Vector3 RotationDegrees { get; }
    public bool Visibility { get; }
    public IReadOnlyList<BlockbenchCube> Cubes { get; }
    public IReadOnlyList<BlockbenchBone> Children { get; }

    internal int Index { get; set; } = -1;
    internal readonly Vector3 OriginScaled;
    internal readonly Vector3 BaseRotationRadians;

    public BlockbenchBone(
        string uuid,
        string name,
        Vector3 origin,
        Vector3 rotationDegrees,
        bool visibility,
        IReadOnlyList<BlockbenchCube> cubes,
        IReadOnlyList<BlockbenchBone> children)
    {
        Uuid = uuid;
        Name = name;
        Origin = origin;
        RotationDegrees = rotationDegrees;
        Visibility = visibility;
        Cubes = cubes;
        Children = children;
        OriginScaled = origin * BlockbenchModel.UnitScale;
        BaseRotationRadians = rotationDegrees * (MathF.PI / 180f);
    }
}

internal readonly struct BonePose
{
    public readonly Vector3 RotationRadians;
    public readonly Vector3 PositionOffset;
    public readonly Vector3 Scale;
    public readonly bool? Visible;

    public static BonePose Identity => new(Vector3.Zero, Vector3.Zero, Vector3.One, null);

    public BonePose(Vector3 rotationRadians, Vector3 positionOffset, Vector3 scale, bool? visible = null)
    {
        RotationRadians = rotationRadians;
        PositionOffset = positionOffset;
        Scale = scale;
        Visible = visible;
    }

    public static BonePose Rotate(float x = 0f, float y = 0f, float z = 0f) =>
        new(new Vector3(x, y, z), Vector3.Zero, Vector3.One, null);

    public static BonePose RotateAndMove(Vector3 rotationRadians, Vector3 positionOffset) =>
        new(rotationRadians, positionOffset, Vector3.One, null);

    public static BonePose Hidden => new(Vector3.Zero, Vector3.Zero, Vector3.One, false);
}

internal sealed class MobPose
{
    private readonly Dictionary<string, BonePose> _bones = new(24, StringComparer.Ordinal);
    private BlockbenchModel _boundModel;
    private BonePose[] _indexed = Array.Empty<BonePose>();
    private bool[] _hasIndexed = Array.Empty<bool>();
    private int _boundCount;

    public Vector3 RootPositionOffset;
    public Vector3 RootRotationRadians;
    public float RootScale = 1f;

    public void Bind(BlockbenchModel model)
    {
        _boundModel = model;
        _boundCount = model?.BoneCount ?? 0;
        if (_boundCount > _indexed.Length)
        {
            int next = Math.Max(_boundCount, 32);
            Array.Resize(ref _indexed, next);
            Array.Resize(ref _hasIndexed, next);
        }
    }

    public void Clear()
    {
        _bones.Clear();
        _boundModel = null;
        _boundCount = 0;
        RootPositionOffset = Vector3.Zero;
        RootRotationRadians = Vector3.Zero;
        RootScale = 1f;
    }

    public void Clear(BlockbenchModel model)
    {
        _bones.Clear();
        Bind(model);
        if (_boundCount > 0)
            Array.Clear(_hasIndexed, 0, _boundCount);
        RootPositionOffset = Vector3.Zero;
        RootRotationRadians = Vector3.Zero;
        RootScale = 1f;
    }

    // Fast dense-index bone mutators (no string hashing).
    public void Set(int boneIndex, BonePose pose)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        _indexed[boneIndex] = pose;
        _hasIndexed[boneIndex] = true;
    }

    public void Hide(int boneIndex)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        _indexed[boneIndex] = BonePose.Hidden;
        _hasIndexed[boneIndex] = true;
    }

    public void Show(int boneIndex)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        _indexed[boneIndex] = new BonePose(Vector3.Zero, Vector3.Zero, Vector3.One, true);
        _hasIndexed[boneIndex] = true;
    }

    public void AddRotation(int boneIndex, float x = 0f, float y = 0f, float z = 0f)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        if (_hasIndexed[boneIndex])
        {
            BonePose existing = _indexed[boneIndex];
            _indexed[boneIndex] = new BonePose(existing.RotationRadians + new Vector3(x, y, z), existing.PositionOffset, existing.Scale, existing.Visible);
        }
        else
        {
            _indexed[boneIndex] = BonePose.Rotate(x, y, z);
            _hasIndexed[boneIndex] = true;
        }
    }

    public void AddOffset(int boneIndex, Vector3 offset)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        if (_hasIndexed[boneIndex])
        {
            BonePose existing = _indexed[boneIndex];
            _indexed[boneIndex] = new BonePose(existing.RotationRadians, existing.PositionOffset + offset, existing.Scale, existing.Visible);
        }
        else
        {
            _indexed[boneIndex] = new BonePose(Vector3.Zero, offset, Vector3.One, null);
            _hasIndexed[boneIndex] = true;
        }
    }

    public void SetScale(int boneIndex, float uniform) => SetScale(boneIndex, new Vector3(uniform));

    public void SetScale(int boneIndex, Vector3 scale)
    {
        if ((uint)boneIndex >= (uint)_boundCount) return;
        if (_hasIndexed[boneIndex])
        {
            BonePose existing = _indexed[boneIndex];
            _indexed[boneIndex] = new BonePose(existing.RotationRadians, existing.PositionOffset, scale, existing.Visible);
        }
        else
        {
            _indexed[boneIndex] = new BonePose(Vector3.Zero, Vector3.Zero, scale, null);
            _hasIndexed[boneIndex] = true;
        }
    }

    // Backward-compatible string overloads.
    public void Set(string boneName, BonePose pose)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { Set(idx, pose); return; }
        }
        _bones[boneName] = pose;
    }

    public void Hide(string boneName)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { Hide(idx); return; }
        }
        _bones[boneName] = BonePose.Hidden;
    }

    public void Show(string boneName)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { Show(idx); return; }
        }
        _bones[boneName] = new BonePose(Vector3.Zero, Vector3.Zero, Vector3.One, true);
    }

    public void AddRotation(string boneName, float x = 0f, float y = 0f, float z = 0f)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { AddRotation(idx, x, y, z); return; }
        }
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians + new Vector3(x, y, z), existing.PositionOffset, existing.Scale, existing.Visible);
        else
            _bones[boneName] = BonePose.Rotate(x, y, z);
    }

    public void AddOffset(string boneName, Vector3 offset)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { AddOffset(idx, offset); return; }
        }
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians, existing.PositionOffset + offset, existing.Scale, existing.Visible);
        else
            _bones[boneName] = new BonePose(Vector3.Zero, offset, Vector3.One, null);
    }

    public void SetScale(string boneName, float uniform) => SetScale(boneName, new Vector3(uniform));

    public void SetScale(string boneName, Vector3 scale)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0) { SetScale(idx, scale); return; }
        }
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians, existing.PositionOffset, scale, existing.Visible);
        else
            _bones[boneName] = new BonePose(Vector3.Zero, Vector3.Zero, scale, null);
    }

    public bool TryGet(string boneName, out BonePose pose)
    {
        if (_boundModel != null)
        {
            int idx = _boundModel.TryGetBoneIndex(boneName);
            if (idx >= 0 && (uint)idx < (uint)_boundCount && _hasIndexed[idx])
            {
                pose = _indexed[idx];
                return true;
            }
        }
        return _bones.TryGetValue(boneName, out pose);
    }

    internal bool TryGet(BlockbenchModel model, int boneIndex, string boneName, out BonePose pose)
    {
        if (ReferenceEquals(_boundModel, model) && (uint)boneIndex < (uint)_boundCount)
        {
            if (_hasIndexed[boneIndex])
            {
                pose = _indexed[boneIndex];
                return true;
            }
            if (_bones.Count == 0)
            {
                pose = default;
                return false;
            }
        }
        return _bones.TryGetValue(boneName, out pose);
    }
}

internal sealed class BlockbenchModel
{
    public const float UnitScale = 1f / 16f;

    public string Name { get; }
    public int TextureWidth { get; }
    public int TextureHeight { get; }
    public IReadOnlyList<BlockbenchCube> Cubes { get; }
    public IReadOnlyList<BlockbenchBone> RootBones { get; }
    public IReadOnlyDictionary<string, BlockbenchBone> BonesByName { get; }
    public int BoneCount { get; }
    internal BlockbenchBone[] AllBones { get; }
    private readonly Dictionary<string, int> _boneIndexByName;

    public BlockbenchModel(
        string name,
        int textureWidth,
        int textureHeight,
        IReadOnlyList<BlockbenchCube> cubes,
        IReadOnlyList<BlockbenchBone> rootBones,
        IReadOnlyDictionary<string, BlockbenchBone> bonesByName)
    {
        Name = name;
        TextureWidth = textureWidth;
        TextureHeight = textureHeight;
        Cubes = cubes;
        RootBones = rootBones;
        BonesByName = bonesByName;

        var list = new List<BlockbenchBone>(bonesByName.Count);
        _boneIndexByName = new Dictionary<string, int>(bonesByName.Count, StringComparer.Ordinal);
        for (int i = 0; i < rootBones.Count; i++)
            IndexBoneRecursive(rootBones[i], list, _boneIndexByName);
        AllBones = list.ToArray();
        BoneCount = AllBones.Length;
    }

    private static void IndexBoneRecursive(BlockbenchBone bone, List<BlockbenchBone> list, Dictionary<string, int> indexMap)
    {
        bone.Index = list.Count;
        list.Add(bone);
        if (!string.IsNullOrEmpty(bone.Name) && !indexMap.ContainsKey(bone.Name))
            indexMap[bone.Name] = bone.Index;
        for (int i = 0; i < bone.Children.Count; i++)
            IndexBoneRecursive(bone.Children[i], list, indexMap);
    }

    public int TryGetBoneIndex(string name)
    {
        if (string.IsNullOrEmpty(name)) return -1;
        return _boneIndexByName.TryGetValue(name, out int idx) ? idx : -1;
    }

    public int VisibleCubeCount(Predicate<string> hiddenBone = null)
    {
        int total = 0;
        for (int i = 0; i < RootBones.Count; i++)
            total += CountBoneCubes(RootBones[i], hiddenBone);
        return total;
    }

    private static int CountBoneCubes(BlockbenchBone bone, Predicate<string> hiddenBone)
    {
        if (!bone.Visibility || (hiddenBone != null && hiddenBone(bone.Name))) return 0;
        int count = 0;
        for (int i = 0; i < bone.Cubes.Count; i++)
            if (bone.Cubes[i].Visibility) count++;
        for (int i = 0; i < bone.Children.Count; i++)
            count += CountBoneCubes(bone.Children[i], hiddenBone);
        return count;
    }

    public void AppendTo(
        CuboidModelBuilder builder,
        Matrix entityWorld,
        Color tint,
        MobPose pose = null,
        Dictionary<string, Matrix> outBoneMatrices = null,
        string filterBoneSubtree = null,
        Func<string, Color> cubeTint = null,
        bool unshaded = false)
    {
        Matrix startWorld = ApplyRootPose(entityWorld, pose, out Matrix rootModelRot);
        bool insideFilter = filterBoneSubtree == null;
        for (int i = 0; i < RootBones.Count; i++)
            EmitBone(this, RootBones[i], startWorld, rootModelRot, builder, tint, pose, outBoneMatrices, filterBoneSubtree, insideFilter, cubeTint, unshaded);
    }

    internal void AppendToIndexed(
        CuboidModelBuilder builder,
        Matrix entityWorld,
        Color tint,
        MobPose pose,
        Matrix[] outBoneMatrices,
        Func<string, Color> cubeTint = null,
        bool unshaded = false)
    {
        Matrix startWorld = ApplyRootPose(entityWorld, pose, out Matrix rootModelRot);
        for (int i = 0; i < RootBones.Count; i++)
            EmitBoneIndexed(this, RootBones[i], startWorld, rootModelRot, builder, tint, pose, outBoneMatrices, cubeTint, unshaded);
    }

    private static Matrix ApplyRootPose(Matrix entityWorld, MobPose pose, out Matrix rootModelRot)
    {
        Matrix rootLocal = Matrix.Identity;
        rootModelRot = Matrix.Identity;
        if (pose != null)
        {
            if (pose.RootScale != 1f)
                rootLocal = Matrix.CreateScale(pose.RootScale);
            if (pose.RootRotationRadians != Vector3.Zero)
            {
                Matrix rot = CreateEulerXyz(pose.RootRotationRadians);
                rootLocal *= rot;
                rootModelRot = rot;
            }
            if (pose.RootPositionOffset != Vector3.Zero)
                rootLocal *= Matrix.CreateTranslation(pose.RootPositionOffset);
        }
        return rootLocal * entityWorld;
    }

    public void EvaluateBoneMatrices(
        Matrix entityWorld,
        MobPose pose,
        Dictionary<string, Matrix> outBoneMatrices)
    {
        outBoneMatrices.Clear();
        Matrix startWorld = ApplyRootPose(entityWorld, pose, out _);
        for (int i = 0; i < RootBones.Count; i++)
            EvalBoneOnly(this, RootBones[i], startWorld, pose, outBoneMatrices);
    }

    private static void EvalBoneOnly(
        BlockbenchModel model,
        BlockbenchBone bone,
        Matrix parentWorld,
        MobPose pose,
        Dictionary<string, Matrix> outBoneMatrices)
    {
        BonePose p = BonePose.Identity;
        if (pose != null && pose.TryGet(model, bone.Index, bone.Name, out BonePose bp))
            p = bp;
        if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

        Matrix boneLocal = ComputeBoneLocal(bone, in p, out _);
        Matrix boneWorld = boneLocal * parentWorld;
        if (!string.IsNullOrEmpty(bone.Name))
            outBoneMatrices[bone.Name] = boneWorld;

        for (int i = 0; i < bone.Children.Count; i++)
            EvalBoneOnly(model, bone.Children[i], boneWorld, pose, outBoneMatrices);
    }

    private static void EmitBone(
        BlockbenchModel model,
        BlockbenchBone bone,
        Matrix parentWorld,
        Matrix parentModelRot,
        CuboidModelBuilder builder,
        Color tint,
        MobPose pose,
        Dictionary<string, Matrix> outBoneMatrices,
        string filterBoneSubtree,
        bool insideFilter,
        Func<string, Color> cubeTint,
        bool unshaded)
    {
        BonePose p = BonePose.Identity;
        if (pose != null && pose.TryGet(model, bone.Index, bone.Name, out BonePose bp))
            p = bp;
        if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

        Matrix boneLocal = ComputeBoneLocal(bone, in p, out Matrix boneRot);
        Matrix boneWorld = boneLocal * parentWorld;
        Matrix boneModelRot = boneRot * parentModelRot;

        if (outBoneMatrices != null && !string.IsNullOrEmpty(bone.Name))
            outBoneMatrices[bone.Name] = boneWorld;

        bool emitHere = insideFilter || string.Equals(bone.Name, filterBoneSubtree, StringComparison.Ordinal);

        if (emitHere && builder != null)
            EmitBoneCubes(bone, boneWorld, boneModelRot, builder, tint, cubeTint, unshaded);

        for (int i = 0; i < bone.Children.Count; i++)
            EmitBone(model, bone.Children[i], boneWorld, boneModelRot, builder, tint, pose, outBoneMatrices, filterBoneSubtree, emitHere, cubeTint, unshaded);
    }

    private static void EmitBoneIndexed(
        BlockbenchModel model,
        BlockbenchBone bone,
        Matrix parentWorld,
        Matrix parentModelRot,
        CuboidModelBuilder builder,
        Color tint,
        MobPose pose,
        Matrix[] outBoneMatrices,
        Func<string, Color> cubeTint,
        bool unshaded)
    {
        BonePose p = BonePose.Identity;
        if (pose != null && pose.TryGet(model, bone.Index, bone.Name, out BonePose bp))
            p = bp;
        if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

        Matrix boneLocal = ComputeBoneLocal(bone, in p, out Matrix boneRot);
        Matrix boneWorld = boneLocal * parentWorld;
        Matrix boneModelRot = boneRot * parentModelRot;

        if (outBoneMatrices != null && (uint)bone.Index < (uint)outBoneMatrices.Length)
            outBoneMatrices[bone.Index] = boneWorld;

        if (builder != null)
            EmitBoneCubes(bone, boneWorld, boneModelRot, builder, tint, cubeTint, unshaded);

        for (int i = 0; i < bone.Children.Count; i++)
            EmitBoneIndexed(model, bone.Children[i], boneWorld, boneModelRot, builder, tint, pose, outBoneMatrices, cubeTint, unshaded);
    }

    private static void EmitBoneCubes(
        BlockbenchBone bone,
        Matrix boneWorld,
        Matrix boneModelRot,
        CuboidModelBuilder builder,
        Color tint,
        Func<string, Color> cubeTint,
        bool unshaded)
    {
        var cubes = bone.Cubes;
        for (int i = 0; i < cubes.Count; i++)
        {
            BlockbenchCube cube = cubes[i];
            if (!cube.Visibility) continue;

            Matrix cubeWorld = cube.HasRotation ? cube.LocalTransformMatrix * boneWorld : boneWorld;
            Matrix cubeModelRot = cube.HasRotation ? cube.LocalRotationMatrix * boneModelRot : boneModelRot;

            Color finalTint = tint;
            if (cubeTint != null)
            {
                Color local = cubeTint(cube.Name);
                finalTint = new Color(
                    (int)tint.R * local.R / 255,
                    (int)tint.G * local.G / 255,
                    (int)tint.B * local.B / 255,
                    (int)tint.A * local.A / 255);
            }

            builder.CuboidBoxUv(cube.MinScaled, cube.MaxScaled, cube.RawSizeUnits, cube.UvOffset, cubeWorld, cubeModelRot, finalTint, cube.BoxUv ? null : cube.Faces, unshaded);
        }
    }

    private static Matrix ComputeBoneLocal(BlockbenchBone bone, in BonePose p, out Matrix rotMatrix)
    {
        Vector3 totalRot = bone.BaseRotationRadians + p.RotationRadians;
        rotMatrix = totalRot == Vector3.Zero ? Matrix.Identity : CreateEulerXyz(totalRot);

        bool hasScale = p.Scale != Vector3.One;
        bool hasRot = totalRot != Vector3.Zero;
        if (!hasScale && !hasRot)
            return p.PositionOffset == Vector3.Zero ? Matrix.Identity : Matrix.CreateTranslation(p.PositionOffset);

        Vector3 pivot = bone.OriginScaled;
        Matrix m = Matrix.CreateTranslation(-pivot);
        if (hasScale) m *= Matrix.CreateScale(p.Scale);
        if (hasRot) m *= rotMatrix;
        m *= Matrix.CreateTranslation(pivot);
        if (p.PositionOffset != Vector3.Zero)
            m *= Matrix.CreateTranslation(p.PositionOffset);
        return m;
    }

    internal static Matrix CreateEulerXyz(Vector3 radians) =>
        Matrix.CreateRotationX(radians.X) * Matrix.CreateRotationY(radians.Y) * Matrix.CreateRotationZ(radians.Z);

    public static Rectangle[] ComputeBoxUvRects(Vector3 rawSizeUnits, Vector2 uvOffset)
    {
        int dx = (int)MathF.Round(rawSizeUnits.X);
        int dy = (int)MathF.Round(rawSizeUnits.Y);
        int dz = (int)MathF.Round(rawSizeUnits.Z);
        int u = (int)MathF.Round(uvOffset.X);
        int v = (int)MathF.Round(uvOffset.Y);
        return new[]
        {
            new Rectangle(u + dz, v, dx, dz),                 // Up (+Y)
            new Rectangle(u + dz + dx, v, dx, dz),            // Down (-Y)
            new Rectangle(u, v + dz, dz, dy),                 // Left (+X, east)
            new Rectangle(u + dz, v + dz, dx, dy),            // Front (-Z, north)
            new Rectangle(u + dz + dx, v + dz, dz, dy),       // Right (-X, west)
            new Rectangle(u + dz + dx + dz, v + dz, dx, dy),  // Back (+Z, south)
        };
    }
}
