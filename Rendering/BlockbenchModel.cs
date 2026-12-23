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
    public Vector3 RootPositionOffset;
    public Vector3 RootRotationRadians;
    public float RootScale = 1f;

    public void Clear()
    {
        _bones.Clear();
        RootPositionOffset = Vector3.Zero;
        RootRotationRadians = Vector3.Zero;
        RootScale = 1f;
    }

    public void Set(string boneName, BonePose pose) => _bones[boneName] = pose;

    public void Hide(string boneName) => _bones[boneName] = BonePose.Hidden;
    public void Show(string boneName) => _bones[boneName] = new BonePose(Vector3.Zero, Vector3.Zero, Vector3.One, true);

    public void AddRotation(string boneName, float x = 0f, float y = 0f, float z = 0f)
    {
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians + new Vector3(x, y, z), existing.PositionOffset, existing.Scale, existing.Visible);
        else
            _bones[boneName] = BonePose.Rotate(x, y, z);
    }

    public void AddOffset(string boneName, Vector3 offset)
    {
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians, existing.PositionOffset + offset, existing.Scale, existing.Visible);
        else
            _bones[boneName] = new BonePose(Vector3.Zero, offset, Vector3.One, null);
    }

    public void SetScale(string boneName, float uniform) => SetScale(boneName, new Vector3(uniform));

    public void SetScale(string boneName, Vector3 scale)
    {
        if (_bones.TryGetValue(boneName, out BonePose existing))
            _bones[boneName] = new BonePose(existing.RotationRadians, existing.PositionOffset, scale, existing.Visible);
        else
            _bones[boneName] = new BonePose(Vector3.Zero, Vector3.Zero, scale, null);
    }

    public bool TryGet(string boneName, out BonePose pose) => _bones.TryGetValue(boneName, out pose);
}

internal sealed class BlockbenchModel
{
    public const float UnitScale = 1f / 16f;
    private const float DegToRad = MathF.PI / 180f;

    public string Name { get; }
    public int TextureWidth { get; }
    public int TextureHeight { get; }
    public IReadOnlyList<BlockbenchCube> Cubes { get; }
    public IReadOnlyList<BlockbenchBone> RootBones { get; }
    public IReadOnlyDictionary<string, BlockbenchBone> BonesByName { get; }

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
        Matrix rootLocal = Matrix.Identity;
        Matrix rootModelRot = Matrix.Identity;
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

        Matrix startWorld = rootLocal * entityWorld;
        bool insideFilter = filterBoneSubtree == null;
        for (int i = 0; i < RootBones.Count; i++)
            EmitBone(RootBones[i], startWorld, rootModelRot, builder, tint, pose, outBoneMatrices, filterBoneSubtree, insideFilter, cubeTint, unshaded);
    }

    public void EvaluateBoneMatrices(
        Matrix entityWorld,
        MobPose pose,
        Dictionary<string, Matrix> outBoneMatrices)
    {
        outBoneMatrices.Clear();
        Matrix rootLocal = Matrix.Identity;
        if (pose != null)
        {
            if (pose.RootScale != 1f)
                rootLocal = Matrix.CreateScale(pose.RootScale);
            if (pose.RootRotationRadians != Vector3.Zero)
                rootLocal *= CreateEulerXyz(pose.RootRotationRadians);
            if (pose.RootPositionOffset != Vector3.Zero)
                rootLocal *= Matrix.CreateTranslation(pose.RootPositionOffset);
        }

        Matrix startWorld = rootLocal * entityWorld;
        for (int i = 0; i < RootBones.Count; i++)
            EvalBoneOnly(RootBones[i], startWorld, pose, outBoneMatrices);
    }

    private static void EvalBoneOnly(
        BlockbenchBone bone,
        Matrix parentWorld,
        MobPose pose,
        Dictionary<string, Matrix> outBoneMatrices)
    {
        BonePose p = BonePose.Identity;
        if (pose != null && pose.TryGet(bone.Name, out BonePose bp))
            p = bp;
        if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

        Matrix boneLocal = ComputeBoneLocal(bone, in p, out _);
        Matrix boneWorld = boneLocal * parentWorld;
        if (!string.IsNullOrEmpty(bone.Name))
            outBoneMatrices[bone.Name] = boneWorld;

        for (int i = 0; i < bone.Children.Count; i++)
            EvalBoneOnly(bone.Children[i], boneWorld, pose, outBoneMatrices);
    }

    private static void EmitBone(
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
        if (pose != null && pose.TryGet(bone.Name, out BonePose bp))
            p = bp;
        if (p.Visible == false || (p.Visible == null && !bone.Visibility)) return;

        Matrix boneLocal = ComputeBoneLocal(bone, in p, out Matrix boneRot);
        Matrix boneWorld = boneLocal * parentWorld;
        Matrix boneModelRot = boneRot * parentModelRot;

        if (outBoneMatrices != null && !string.IsNullOrEmpty(bone.Name))
            outBoneMatrices[bone.Name] = boneWorld;

        bool emitHere = insideFilter || string.Equals(bone.Name, filterBoneSubtree, StringComparison.Ordinal);

        if (emitHere && builder != null)
        {
            for (int i = 0; i < bone.Cubes.Count; i++)
            {
                BlockbenchCube cube = bone.Cubes[i];
                if (!cube.Visibility) continue;

                Vector3 min = (cube.From - new Vector3(cube.Inflate)) * UnitScale;
                Vector3 max = (cube.To + new Vector3(cube.Inflate)) * UnitScale;
                Matrix cubeWorld = boneWorld;
                Matrix cubeModelRot = boneModelRot;

                if (cube.RotationDegrees != Vector3.Zero)
                {
                    Vector3 cp = cube.Origin * UnitScale;
                    Matrix cRot = CreateEulerXyz(cube.RotationDegrees * DegToRad);
                    Matrix cLocal = Matrix.CreateTranslation(-cp) * cRot * Matrix.CreateTranslation(cp);
                    cubeWorld = cLocal * boneWorld;
                    cubeModelRot = cRot * boneModelRot;
                }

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

                builder.CuboidBoxUv(min, max, cube.RawSizeUnits, cube.UvOffset, cubeWorld, cubeModelRot, finalTint, cube.BoxUv ? null : cube.Faces, unshaded);
            }
        }

        for (int i = 0; i < bone.Children.Count; i++)
            EmitBone(bone.Children[i], boneWorld, boneModelRot, builder, tint, pose, outBoneMatrices, filterBoneSubtree, emitHere, cubeTint, unshaded);
    }

    private static Matrix ComputeBoneLocal(BlockbenchBone bone, in BonePose p, out Matrix rotMatrix)
    {
        Vector3 pivot = bone.Origin * UnitScale;
        Vector3 totalRot = bone.RotationDegrees * DegToRad + p.RotationRadians;
        rotMatrix = totalRot == Vector3.Zero ? Matrix.Identity : CreateEulerXyz(totalRot);

        bool hasScale = p.Scale != Vector3.One;
        bool hasRot = totalRot != Vector3.Zero;
        if (!hasScale && !hasRot)
            return p.PositionOffset == Vector3.Zero ? Matrix.Identity : Matrix.CreateTranslation(p.PositionOffset);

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
