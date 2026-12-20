using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;

namespace MDSM.Rendering;

internal static class BlockbenchModelLoader
{
    public static BlockbenchModel LoadFromContent(string relativePath)
    {
        string path = ResolvePath(relativePath);
        string json = File.ReadAllText(path);
        return Parse(json, Path.GetFileNameWithoutExtension(relativePath));
    }

    public static string ResolvePath(string relativePath)
    {
        string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar);
        string baseCandidate = Path.Combine(AppContext.BaseDirectory, "Content", normalized);
        if (File.Exists(baseCandidate)) return baseCandidate;

        string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), "Content", normalized);
        if (File.Exists(cwdCandidate)) return cwdCandidate;

        throw new FileNotFoundException($"Blockbench model file not found: {relativePath}", baseCandidate);
    }

    public static BlockbenchModel Parse(string json, string fallbackName = "model")
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;

        string name = root.TryGetProperty("name", out JsonElement nameEl) && nameEl.ValueKind == JsonValueKind.String
            ? nameEl.GetString() ?? fallbackName
            : fallbackName;

        int texWidth = 64, texHeight = 64;
        if (root.TryGetProperty("resolution", out JsonElement resEl) && resEl.ValueKind == JsonValueKind.Object)
        {
            if (resEl.TryGetProperty("width", out JsonElement wEl)) texWidth = wEl.GetInt32();
            if (resEl.TryGetProperty("height", out JsonElement hEl)) texHeight = hEl.GetInt32();
        }
        if (texWidth <= 0 || texHeight <= 0)
            throw new InvalidDataException($"Invalid texture resolution {texWidth}x{texHeight} in model '{name}'.");

        var cubes = new List<BlockbenchCube>();
        var cubesByUuid = new Dictionary<string, BlockbenchCube>(StringComparer.Ordinal);

        if (root.TryGetProperty("elements", out JsonElement elementsEl) && elementsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement el in elementsEl.EnumerateArray())
            {
                if (el.TryGetProperty("type", out JsonElement typeEl) && typeEl.ValueKind == JsonValueKind.String &&
                    !string.Equals(typeEl.GetString(), "cube", StringComparison.OrdinalIgnoreCase))
                    continue;

                string uuid = el.TryGetProperty("uuid", out JsonElement idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString() : Guid.NewGuid().ToString();
                string cubeName = el.TryGetProperty("name", out JsonElement cnEl) ? cnEl.GetString() ?? "cube" : "cube";
                Vector3 from = ReadVec3(el, "from", Vector3.Zero);
                Vector3 to = ReadVec3(el, "to", Vector3.Zero);
                Vector3 origin = ReadVec3(el, "origin", Vector3.Zero);
                Vector3 rotation = ReadVec3(el, "rotation", Vector3.Zero);
                float inflate = el.TryGetProperty("inflate", out JsonElement infEl) ? infEl.GetSingle() : 0f;
                bool hasUvOffset = el.TryGetProperty("uv_offset", out JsonElement uvOffEl) && uvOffEl.ValueKind == JsonValueKind.Array;
                bool boxUv = el.TryGetProperty("box_uv", out JsonElement buEl) ? buEl.GetBoolean() : hasUvOffset;
                Vector2 uvOffset = hasUvOffset ? ReadVec2(uvOffEl) : Vector2.Zero;
                bool visible = !el.TryGetProperty("visibility", out JsonElement visEl) || visEl.GetBoolean();

                ValidateFinite(from, name, cubeName, "from");
                ValidateFinite(to, name, cubeName, "to");
                ValidateFinite(origin, name, cubeName, "origin");
                ValidateFinite(rotation, name, cubeName, "rotation");
                if (!float.IsFinite(inflate))
                    throw new InvalidDataException($"Non-finite inflate on cube '{cubeName}' in '{name}'.");

                BlockbenchFaceUvs? faces = null;
                if (!boxUv && el.TryGetProperty("faces", out JsonElement facesEl) && facesEl.ValueKind == JsonValueKind.Object)
                {
                    faces = new BlockbenchFaceUvs(
                        ReadFaceUv(facesEl, "north"),
                        ReadFaceUv(facesEl, "south"),
                        ReadFaceUv(facesEl, "east"),
                        ReadFaceUv(facesEl, "west"),
                        ReadFaceUv(facesEl, "up"),
                        ReadFaceUv(facesEl, "down"));
                }

                if (boxUv)
                {
                    Vector3 rawSize = to - from;
                    int dx = (int)MathF.Round(rawSize.X);
                    int dy = (int)MathF.Round(rawSize.Y);
                    int dz = (int)MathF.Round(rawSize.Z);
                    int u = (int)MathF.Round(uvOffset.X);
                    int v = (int)MathF.Round(uvOffset.Y);
                    int islandW = 2 * dz + 2 * dx;
                    int islandH = dz + dy;
                    if (u < 0 || v < 0 || u + islandW > texWidth || v + islandH > texHeight)
                        throw new InvalidDataException(
                            $"Box UV island ({u},{v},{islandW}x{islandH}) for cube '{cubeName}' exceeds {texWidth}x{texHeight} in '{name}'.");
                }

                var cube = new BlockbenchCube(uuid, cubeName, from, to, origin, rotation, inflate, boxUv, uvOffset, faces, visible);
                cubes.Add(cube);
                cubesByUuid[uuid] = cube;
            }
        }

        var bonesByName = new Dictionary<string, BlockbenchBone>(StringComparer.Ordinal);
        var rootBones = new List<BlockbenchBone>();

        if (root.TryGetProperty("outliner", out JsonElement outlinerEl) && outlinerEl.ValueKind == JsonValueKind.Array)
        {
            var looseCubes = new List<BlockbenchCube>();
            foreach (JsonElement item in outlinerEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    string refId = item.GetString()!;
                    if (!cubesByUuid.TryGetValue(refId, out BlockbenchCube cube))
                        throw new InvalidDataException($"Outliner references missing cube UUID '{refId}' in '{name}'.");
                    looseCubes.Add(cube);
                }
                else if (item.ValueKind == JsonValueKind.Object)
                {
                    BlockbenchBone bone = ParseBone(item, cubesByUuid, bonesByName, name);
                    rootBones.Add(bone);
                }
            }
            if (looseCubes.Count > 0)
            {
                var implicitRoot = new BlockbenchBone("implicit-root", "root", Vector3.Zero, Vector3.Zero, true, looseCubes, Array.Empty<BlockbenchBone>());
                rootBones.Insert(0, implicitRoot);
                bonesByName.TryAdd("root", implicitRoot);
            }
        }
        else if (cubes.Count > 0)
        {
            var implicitRoot = new BlockbenchBone("implicit-root", "root", Vector3.Zero, Vector3.Zero, true, cubes, Array.Empty<BlockbenchBone>());
            rootBones.Add(implicitRoot);
            bonesByName.TryAdd("root", implicitRoot);
        }

        return new BlockbenchModel(name, texWidth, texHeight, cubes, rootBones, bonesByName);
    }

    private static BlockbenchBone ParseBone(
        JsonElement el,
        Dictionary<string, BlockbenchCube> cubesByUuid,
        Dictionary<string, BlockbenchBone> bonesByName,
        string modelName)
    {
        string uuid = el.TryGetProperty("uuid", out JsonElement idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString() : Guid.NewGuid().ToString();
        string boneName = el.TryGetProperty("name", out JsonElement nEl) ? nEl.GetString() ?? "bone" : "bone";
        Vector3 origin = ReadVec3(el, "origin", Vector3.Zero);
        Vector3 rotation = ReadVec3(el, "rotation", Vector3.Zero);
        bool visible = !el.TryGetProperty("visibility", out JsonElement visEl) || visEl.GetBoolean();
        ValidateFinite(origin, modelName, boneName, "bone.origin");
        ValidateFinite(rotation, modelName, boneName, "bone.rotation");

        var boneCubes = new List<BlockbenchCube>();
        var children = new List<BlockbenchBone>();

        if (el.TryGetProperty("children", out JsonElement childrenEl) && childrenEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in childrenEl.EnumerateArray())
            {
                if (child.ValueKind == JsonValueKind.String)
                {
                    string refId = child.GetString()!;
                    if (!cubesByUuid.TryGetValue(refId, out BlockbenchCube cube))
                        throw new InvalidDataException($"Bone '{boneName}' references missing cube UUID '{refId}' in '{modelName}'.");
                    boneCubes.Add(cube);
                }
                else if (child.ValueKind == JsonValueKind.Object)
                {
                    children.Add(ParseBone(child, cubesByUuid, bonesByName, modelName));
                }
            }
        }

        var bone = new BlockbenchBone(uuid, boneName, origin, rotation, visible, boneCubes, children);
        if (!string.IsNullOrEmpty(boneName))
            bonesByName[boneName] = bone;
        return bone;
    }

    private static BlockbenchFaceUv? ReadFaceUv(JsonElement facesEl, string faceName)
    {
        if (!facesEl.TryGetProperty(faceName, out JsonElement fEl) || fEl.ValueKind != JsonValueKind.Object)
            return null;
        if (!fEl.TryGetProperty("uv", out JsonElement uvEl) || uvEl.ValueKind != JsonValueKind.Array || uvEl.GetArrayLength() < 4)
            return null;
        return new BlockbenchFaceUv(uvEl[0].GetSingle(), uvEl[1].GetSingle(), uvEl[2].GetSingle(), uvEl[3].GetSingle());
    }

    private static Vector3 ReadVec3(JsonElement obj, string prop, Vector3 fallback)
    {
        if (!obj.TryGetProperty(prop, out JsonElement arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() < 3)
            return fallback;
        return new Vector3(arr[0].GetSingle(), arr[1].GetSingle(), arr[2].GetSingle());
    }

    private static Vector2 ReadVec2(JsonElement arr) =>
        arr.GetArrayLength() >= 2 ? new Vector2(arr[0].GetSingle(), arr[1].GetSingle()) : Vector2.Zero;

    private static void ValidateFinite(Vector3 v, string model, string element, string field)
    {
        if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
            throw new InvalidDataException($"Non-finite {field} on '{element}' in model '{model}'.");
    }
}
