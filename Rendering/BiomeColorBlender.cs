using System;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Worlds;

namespace MDSM.Rendering;

// Zero-allocation 2D separable box-blur biome color blender operating in fixed-point linear RGB.
// Samples a (16 + 2R) x (16 + 2R) halo from the deterministic Climate resolver so adjacent chunks
// compute bit-for-bit identical blended tints along shared borders with O(1) per-voxel lookup.
internal sealed class BiomeColorBlender
{
    public const int BiomeCount = 8;
    public const int MaxRadius = GameSettings.MaximumBiomeBlend;
    private const int ChunkSize = Chunk.Size;
    private const int MaxSpan = ChunkSize + 2 * MaxRadius;
    private const int LinearScale = 16384;

    private static readonly int[] SrgbToLinear = BuildSrgbToLinear();
    private static readonly byte[] LinearToSrgb = BuildLinearToSrgb();

    private readonly byte[] _haloBiomes = new byte[MaxSpan * MaxSpan];
    private readonly int[] _hR = new int[ChunkSize * MaxSpan];
    private readonly int[] _hG = new int[ChunkSize * MaxSpan];
    private readonly int[] _hB = new int[ChunkSize * MaxSpan];

    private readonly Color[] _grass = new Color[ChunkSize * ChunkSize];
    private readonly Color[] _foliage = new Color[ChunkSize * ChunkSize];
    private readonly Color[] _water = new Color[ChunkSize * ChunkSize];

    private Color _nativeGrass;
    private bool _uniformHalo;
    private Biome _uniformBiome;

    private static int[] BuildSrgbToLinear()
    {
        var table = new int[256];
        for (int i = 0; i < 256; i++)
            table[i] = (int)Math.Round(Math.Pow(i / 255.0, 2.2) * LinearScale);
        return table;
    }

    private static byte[] BuildLinearToSrgb()
    {
        var table = new byte[LinearScale + 1];
        for (int i = 0; i <= LinearScale; i++)
            table[i] = (byte)Math.Clamp((int)Math.Round(Math.Pow(i / (double)LinearScale, 1.0 / 2.2) * 255.0), 0, 255);
        return table;
    }

    internal static Color NativeGrassColor(SeasonProfile profile) => profile switch
    {
        SeasonProfile.Spring => new Color(124, 188, 90),
        SeasonProfile.Autumn => new Color(188, 141, 56),
        SeasonProfile.Winter => new Color(188, 175, 138),
        SeasonProfile.NuclearWinter => new Color(110, 110, 100),
        _ => new Color(100, 156, 56),
    };

    internal static Color RawGrassColor(Biome biome, SeasonProfile profile)
    {
        if (ChunkMeshBuilder.TryBiomeGrassTint(biome, profile, out Color tint, out _))
            return tint;
        if (biome == Biome.Desert)
            return profile switch
            {
                SeasonProfile.Autumn => new Color(196, 154, 68),
                SeasonProfile.Winter => new Color(176, 162, 110),
                _ => new Color(192, 166, 76),
            };
        if (biome == Biome.SnowyForest)
            return profile switch
            {
                SeasonProfile.Autumn => new Color(138, 148, 108),
                SeasonProfile.Winter => new Color(166, 178, 162),
                _ => new Color(94, 142, 102),
            };
        return NativeGrassColor(profile);
    }

    internal static Color RawFoliageTint(Biome biome, SeasonProfile profile)
    {
        if (profile is not (SeasonProfile.Summer or SeasonProfile.Spring or SeasonProfile.Winter))
            return Color.White;
        return biome switch
        {
            Biome.WildflowerMeadows => new Color(246, 255, 226),
            Biome.WillowFen => new Color(188, 224, 192),
            Biome.DryScrublands => new Color(220, 214, 152),
            Biome.Desert => new Color(226, 206, 134),
            Biome.AlpineHighlands => new Color(212, 232, 216),
            Biome.SnowyForest => new Color(204, 226, 222),
            Biome.IceFlats => new Color(196, 222, 226),
            _ => Color.White,
        };
    }

    internal static Color RawWaterTint(Biome biome) => biome switch
    {
        Biome.WillowFen => new Color(62, 128, 86),         // Murky olive-teal / mossy green-blue
        Biome.AlpineHighlands => new Color(42, 86, 206),   // Deep, crisp icy indigo-blue
        Biome.SnowyForest => new Color(46, 82, 194),       // Cold dark boreal indigo-blue
        Biome.IceFlats => new Color(52, 92, 212),          // Crisp arctic glacial indigo-blue
        Biome.Desert => new Color(46, 184, 198),           // Bright warm oasis turquoise-blue
        Biome.DryScrublands => new Color(66, 166, 178),    // Warm coastal savanna turquoise-blue
        Biome.WildflowerMeadows => new Color(56, 152, 232),// Clear sunlit meadow blue
        _ => new Color(48, 128, 224),                      // Clean classic natural blue (Temperate)
    };

    internal void PrepareTerrain(Climate climate, long absOriginX, long absOriginZ, SeasonProfile profile, int radius)
    {
        radius = Math.Clamp(radius, 0, MaxRadius);
        _nativeGrass = NativeGrassColor(profile);

        if (climate == null || !climate.VariedGeneration)
        {
            _uniformHalo = true;
            _uniformBiome = Biome.Temperate;
            Array.Fill(_grass, _nativeGrass);
            Array.Fill(_foliage, Color.White);
            return;
        }

        SampleHalo(climate, absOriginX, absOriginZ, radius);

        Span<Color> grassPalette = stackalloc Color[BiomeCount];
        Span<Color> foliagePalette = stackalloc Color[BiomeCount];
        for (int i = 0; i < BiomeCount; i++)
        {
            grassPalette[i] = RawGrassColor((Biome)i, profile);
            foliagePalette[i] = RawFoliageTint((Biome)i, profile);
        }

        BlurChannel(radius, grassPalette, _grass);
        BlurChannel(radius, foliagePalette, _foliage);
    }

    internal void PrepareWater(Climate climate, long absOriginX, long absOriginZ, int radius)
    {
        radius = Math.Clamp(radius, 0, MaxRadius);

        if (climate == null || !climate.VariedGeneration)
        {
            _uniformHalo = true;
            _uniformBiome = Biome.Temperate;
            Array.Fill(_water, Color.White);
            return;
        }

        SampleHalo(climate, absOriginX, absOriginZ, radius);

        Span<Color> waterPalette = stackalloc Color[BiomeCount];
        for (int i = 0; i < BiomeCount; i++)
            waterPalette[i] = RawWaterTint((Biome)i);

        BlurChannel(radius, waterPalette, _water);
    }

    internal void PrepareAll(Func<long, long, Biome> sampler, long absOriginX, long absOriginZ, SeasonProfile profile, int radius)
    {
        radius = Math.Clamp(radius, 0, MaxRadius);
        _nativeGrass = NativeGrassColor(profile);

        int span = ChunkSize + 2 * radius;
        long startX = absOriginX - radius;
        long startZ = absOriginZ - radius;
        byte first = (byte)sampler(startX, startZ);
        bool uniform = true;
        for (int rz = 0; rz < span; rz++)
        {
            int rowOffset = rz * span;
            long wz = startZ + rz;
            for (int rx = 0; rx < span; rx++)
            {
                byte b = (byte)sampler(startX + rx, wz);
                _haloBiomes[rowOffset + rx] = b;
                if (b != first) uniform = false;
            }
        }
        _uniformHalo = uniform;
        _uniformBiome = (Biome)first;

        Span<Color> grassPalette = stackalloc Color[BiomeCount];
        Span<Color> foliagePalette = stackalloc Color[BiomeCount];
        Span<Color> waterPalette = stackalloc Color[BiomeCount];
        for (int i = 0; i < BiomeCount; i++)
        {
            Biome biome = (Biome)i;
            grassPalette[i] = RawGrassColor(biome, profile);
            foliagePalette[i] = RawFoliageTint(biome, profile);
            waterPalette[i] = RawWaterTint(biome);
        }

        BlurChannel(radius, grassPalette, _grass);
        BlurChannel(radius, foliagePalette, _foliage);
        BlurChannel(radius, waterPalette, _water);
    }

    internal bool TryGetGrassTint(int lx, int lz, out Color tint)
    {
        if (_uniformHalo && _uniformBiome == Biome.Temperate)
        {
            tint = default;
            return false;
        }
        tint = _grass[lz * ChunkSize + lx];
        if (tint == _nativeGrass)
        {
            tint = default;
            return false;
        }
        return true;
    }

    internal Color GetGrassColor(int lx, int lz) => _grass[lz * ChunkSize + lx];
    internal Color GetFoliageTint(int lx, int lz) => _foliage[lz * ChunkSize + lx];
    internal Color GetWaterTint(int lx, int lz) => _water[lz * ChunkSize + lx];

    private void SampleHalo(Climate climate, long absOriginX, long absOriginZ, int radius)
    {
        int span = ChunkSize + 2 * radius;
        long startX = absOriginX - radius;
        long startZ = absOriginZ - radius;
        byte first = (byte)climate.At(startX, startZ);
        bool uniform = true;
        for (int rz = 0; rz < span; rz++)
        {
            int rowOffset = rz * span;
            long wz = startZ + rz;
            for (int rx = 0; rx < span; rx++)
            {
                byte b = (byte)climate.At(startX + rx, wz);
                _haloBiomes[rowOffset + rx] = b;
                if (b != first) uniform = false;
            }
        }
        _uniformHalo = uniform;
        _uniformBiome = (Biome)first;
    }

    private void BlurChannel(int radius, ReadOnlySpan<Color> palette, Color[] output)
    {
        if (_uniformHalo)
        {
            Array.Fill(output, palette[(int)_uniformBiome]);
            return;
        }

        if (radius == 0)
        {
            for (int i = 0; i < ChunkSize * ChunkSize; i++)
                output[i] = palette[_haloBiomes[i]];
            return;
        }

        Span<int> linR = stackalloc int[BiomeCount];
        Span<int> linG = stackalloc int[BiomeCount];
        Span<int> linB = stackalloc int[BiomeCount];
        for (int i = 0; i < BiomeCount; i++)
        {
            Color c = palette[i];
            linR[i] = SrgbToLinear[c.R];
            linG[i] = SrgbToLinear[c.G];
            linB[i] = SrgbToLinear[c.B];
        }

        int span = ChunkSize + 2 * radius;
        int win = 2 * radius + 1;
        int area = win * win;
        int halfArea = area >> 1;

        // Pass 1: horizontal sliding-window sum across each halo row (span -> 16).
        for (int rz = 0; rz < span; rz++)
        {
            int srcRow = rz * span;
            int dstRow = rz * ChunkSize;
            int sumR = 0, sumG = 0, sumB = 0;
            for (int rx = 0; rx < win; rx++)
            {
                int b = _haloBiomes[srcRow + rx];
                sumR += linR[b];
                sumG += linG[b];
                sumB += linB[b];
            }
            _hR[dstRow] = sumR;
            _hG[dstRow] = sumG;
            _hB[dstRow] = sumB;

            for (int lx = 1; lx < ChunkSize; lx++)
            {
                int leave = _haloBiomes[srcRow + lx - 1];
                int enter = _haloBiomes[srcRow + lx + win - 1];
                sumR += linR[enter] - linR[leave];
                sumG += linG[enter] - linG[leave];
                sumB += linB[enter] - linB[leave];
                _hR[dstRow + lx] = sumR;
                _hG[dstRow + lx] = sumG;
                _hB[dstRow + lx] = sumB;
            }
        }

        // Pass 2: vertical sliding-window sum down each output column (span -> 16), converting back to sRGB.
        for (int lx = 0; lx < ChunkSize; lx++)
        {
            int sumR = 0, sumG = 0, sumB = 0;
            for (int rz = 0; rz < win; rz++)
            {
                int idx = rz * ChunkSize + lx;
                sumR += _hR[idx];
                sumG += _hG[idx];
                sumB += _hB[idx];
            }
            output[lx] = new Color(
                LinearToSrgb[(sumR + halfArea) / area],
                LinearToSrgb[(sumG + halfArea) / area],
                LinearToSrgb[(sumB + halfArea) / area],
                (byte)255);

            for (int lz = 1; lz < ChunkSize; lz++)
            {
                int leaveIdx = (lz - 1) * ChunkSize + lx;
                int enterIdx = (lz + win - 1) * ChunkSize + lx;
                sumR += _hR[enterIdx] - _hR[leaveIdx];
                sumG += _hG[enterIdx] - _hG[leaveIdx];
                sumB += _hB[enterIdx] - _hB[leaveIdx];
                output[lz * ChunkSize + lx] = new Color(
                    LinearToSrgb[(sumR + halfArea) / area],
                    LinearToSrgb[(sumG + halfArea) / area],
                    LinearToSrgb[(sumB + halfArea) / area],
                    (byte)255);
            }
        }
    }
}
