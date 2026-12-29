using System;
using System.Runtime.CompilerServices;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, section-safe depth-adapted ore distributions for the 4 existing MDSM ores
/// across y = -1024 .. surface (GenerationVersion >= 6).
/// Every ore vein is owned by one 16x16x16 SectionCoord and clips into neighbors from a 3x3x3
/// owner scan, guaranteeing order independence across all cubic boundaries.
/// </summary>
internal static class OreDistribution
{
    private readonly record struct OreBand(
        BlockType Ore,
        int MinY,
        int PeakY,
        int MaxY,
        int MaxAttemptsPerSection,
        int MinVein,
        int MaxVein,
        int Salt);

    private static readonly OreBand[] Bands = CreateBands();

    private static OreBand[] CreateBands()
    {
        RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);
        return new OreBand[]
        {
            // Surface & Upper Underground: Coal and Copper remain plentiful early.
            new(BlockType.CoalOre,        -160,   40,  112, 5, 4, 8, 0x434f414c),
            new(BlockType.CopperOre,      -192,   16,   96, 4, 3, 7, 0x434f5032),
            // Iron: accessible early near surface + steady rewarding band deep down.
            new(BlockType.IronOre,        -128,   16,   80, 4, 3, 7, 0x49524f31),
            new(BlockType.IronOre,        -768, -320,  -64, 4, 3, 7, 0x49524f32),
            // Diamond: rare shallow whisper + main deep curve rising smoothly toward the abyss.
            new(BlockType.DiamondOre,     -128,  -32,   16, 1, 2, 3, 0x44494131),
            new(BlockType.DiamondOre,    -1000, -900,  -96, 3, 2, 5, 0x44494132),
            // Phase 2 deep ores: strictly clamped to their respective subterranean heat layers.
            new(DeepContent.TitaniumOre,   -383, -320, -256, 4, 3, 6, 0x54495441),
            new(DeepContent.MolybdenumOre, -511, -448, -384, 4, 3, 6, 0x4d4f4c59),
            new(DeepContent.TantalumOre,   -639, -576, -512, 3, 2, 5, 0x54414e54),
            new(DeepContent.TungstenOre,   -767, -704, -640, 3, 2, 5, 0x54554e47),
            new(DeepContent.HafniumOre,    -895, -832, -768, 3, 2, 4, 0x4841464e),
        };
    }

    private static readonly Point3[] Directions =
    {
        new(1, 0, 0), new(-1, 0, 0),
        new(0, 1, 0), new(0, -1, 0),
        new(0, 0, 1), new(0, 0, -1)
    };

    internal static double TriangularWeight(int y, int minY, int peakY, int maxY)
    {
        if (y <= minY || y >= maxY) return 0.0;
        if (y == peakY) return 1.0;
        return y < peakY
            ? (double)(y - minY) / Math.Max(1, peakY - minY)
            : (double)(maxY - y) / Math.Max(1, maxY - peakY);
    }

    internal static (BlockType Ore, int MinY, int PeakY, int MaxY, int MinVein, int MaxVein)[] ExportBands()
    {
        var result = new (BlockType, int, int, int, int, int)[Bands.Length];
        for (int i = 0; i < Bands.Length; i++)
        {
            var b = Bands[i];
            result[i] = (b.Ore, b.MinY, b.PeakY, b.MaxY, b.MinVein, b.MaxVein);
        }
        return result;
    }

    internal static void GenerateSectionOres(
        int seed,
        SectionCoord section,
        Func<long, int, long, bool> isHostRock,
        Action<int, int, int, BlockType> writeLocal)
    {
        int secMinY = section.BlockY;
        int secMaxY = secMinY + 15;
        long secMinX = section.BlockX;
        long secMaxX = secMinX + 15;
        long secMinZ = section.BlockZ;
        long secMaxZ = secMinZ + 15;

        Span<Point3> cells = stackalloc Point3[8];
        for (int b = 0; b < Bands.Length; b++)
        {
            var band = Bands[b];
            if (secMaxY < band.MinY - 4 || secMinY > band.MaxY + 4) continue;

            for (int oy = section.Y - 1; oy <= section.Y + 1; oy++)
            {
                int ownerMinY = oy * 16;
                int ownerMaxY = ownerMinY + 15;
                if (ownerMaxY < band.MinY || ownerMinY > band.MaxY) continue;
                int midY = ownerMinY + 8;
                double weight = TriangularWeight(midY, band.MinY, band.PeakY, band.MaxY);
                if (weight <= 0.0) continue;

                for (long oz = section.Z - 1; oz <= section.Z + 1; oz++)
                for (long ox = section.X - 1; ox <= section.X + 1; ox++)
                {
                    ulong h = NoiseMath.Hash(seed ^ band.Salt, ox, oy, oz);
                    var rng = new Random(unchecked((int)h));
                    for (int attempt = 0; attempt < band.MaxAttemptsPerSection; attempt++)
                    {
                        if (rng.NextDouble() > weight) { rng.Next(); continue; }
                        long rx = ox * 16 + rng.Next(16);
                        int ry = ownerMinY + rng.Next(16);
                        long rz = oz * 16 + rng.Next(16);
                        if (ry < band.MinY || ry > band.MaxY) continue;
                        // Quick AABB cull before walking the vein (walker clamps |cursor - r| <= 4).
                        if (rx + 4 < secMinX || rx - 4 > secMaxX || ry + 4 < secMinY || ry - 4 > secMaxY || rz + 4 < secMinZ || rz - 4 > secMaxZ)
                            continue;

                        int target = rng.Next(band.MinVein, band.MaxVein + 1);
                        int count = 0;
                        Point3 cursor = new(rx, ry, rz);
                        for (int step = 0; step < 24 && count < target; step++)
                        {
                            if (Math.Abs(cursor.X - rx) <= 4 && Math.Abs(cursor.Y - ry) <= 4 && Math.Abs(cursor.Z - rz) <= 4
                                && cursor.Y >= band.MinY && cursor.Y <= band.MaxY
                                && !ContainsPoint(cells, count, cursor)
                                && isHostRock(cursor.X, cursor.Y, cursor.Z))
                            {
                                cells[count++] = cursor;
                            }
                            cursor = (count > 0 ? cells[rng.Next(count)] : new Point3(rx, ry, rz)) + Directions[rng.Next(6)];
                        }
                        if (count < 2) continue;
                        for (int i = 0; i < count; i++)
                        {
                            var p = cells[i];
                            if (p.X >= secMinX && p.X <= secMaxX && p.Y >= secMinY && p.Y <= secMaxY && p.Z >= secMinZ && p.Z <= secMaxZ)
                                writeLocal((int)(p.X - secMinX), p.Y - secMinY, (int)(p.Z - secMinZ), band.Ore);
                        }
                    }
                }
            }
        }
    }

    private static bool ContainsPoint(ReadOnlySpan<Point3> span, int count, Point3 p)
    {
        for (int i = 0; i < count; i++)
            if (span[i] == p) return true;
        return false;
    }
}
