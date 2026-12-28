using System;
using System.Runtime.CompilerServices;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds.Generation;

/// <summary>
/// Deterministic, zero-allocation geological rock resolver shared by surface (y &gt;= 0)
/// and deep underground (y &lt; 0) world generation.
/// Evaluates rock strata in strict geological precedence without high-frequency dithering:
/// A) Bedrock (handled by caller),
/// B) Abyssal Basalt floor, lava-contact Basalt shells &amp; rare cohesive Marble lenses/contacts,
/// C) Large smooth 3D Granite pluton domes,
/// D) Broad macro geological provinces (Sedimentary Basin, Metamorphic Fold Belt, Igneous Shield).
/// </summary>
internal static class GeologicalRockResolver
{
    private const int PlutonCellSize = 260;
    private const int MarbleCellX = 28;
    private const int MarbleCellY = 18;
    private const int MarbleCellZ = 28;
    internal const int MaxLavaShellRadius = 6;
    internal const byte NoLava = 255;

    internal readonly struct ColumnGeology
    {
        public readonly float SedimentaryWeight;
        public readonly float MetamorphicWeight;
        public readonly float IgneousWeight;
        public readonly float FoldOffsetY;
        public readonly float MetamorphicBandWarp;
        public readonly float LimestoneMinFoldY;
        public readonly float SlateMaxFoldY;
        public readonly float PlutonApexY;
        public readonly float PlutonDomeCapY;
        public readonly float PlutonRadialU;
        public readonly float PlutonAvgR;
        public readonly bool HasPluton;

        public ColumnGeology(
            float sedWeight,
            float metWeight,
            float ignWeight,
            float foldOffsetY,
            float metamorphicBandWarp,
            float limestoneMinFoldY,
            float slateMaxFoldY,
            bool hasPluton,
            float plutonApexY,
            float plutonDomeCapY,
            float plutonRadialU,
            float plutonAvgR)
        {
            SedimentaryWeight = sedWeight;
            MetamorphicWeight = metWeight;
            IgneousWeight = ignWeight;
            FoldOffsetY = foldOffsetY;
            MetamorphicBandWarp = metamorphicBandWarp;
            LimestoneMinFoldY = limestoneMinFoldY;
            SlateMaxFoldY = slateMaxFoldY;
            HasPluton = hasPluton;
            PlutonApexY = plutonApexY;
            PlutonDomeCapY = plutonDomeCapY;
            PlutonRadialU = plutonRadialU;
            PlutonAvgR = plutonAvgR;
        }
    }

    internal readonly struct MarbleLens
    {
        public readonly float CenterX, CenterY, CenterZ;
        public readonly float InvRxSq, InvRySq, InvRzSq;

        public MarbleLens(float cx, float cy, float cz, float rx, float ry, float rz)
        {
            CenterX = cx;
            CenterY = cy;
            CenterZ = cz;
            InvRxSq = 1.0f / (rx * rx);
            InvRySq = 1.0f / (ry * ry);
            InvRzSq = 1.0f / (rz * rz);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double Noise2D(int seed, double x, double z)
    {
        long ix = (long)Math.Floor(x);
        long iz = (long)Math.Floor(z);
        double fx = x - ix;
        double fz = z - iz;
        fx = fx * fx * (3.0 - 2.0 * fx);
        fz = fz * fz * (3.0 - 2.0 * fz);
        double n00 = NoiseMath.Unit(NoiseMath.Hash(seed, ix, 0, iz)) * 2.0 - 1.0;
        double n10 = NoiseMath.Unit(NoiseMath.Hash(seed, ix + 1, 0, iz)) * 2.0 - 1.0;
        double n01 = NoiseMath.Unit(NoiseMath.Hash(seed, ix, 0, iz + 1)) * 2.0 - 1.0;
        double n11 = NoiseMath.Unit(NoiseMath.Hash(seed, ix + 1, 0, iz + 1)) * 2.0 - 1.0;
        double nx0 = n00 + (n10 - n00) * fx;
        double nx1 = n01 + (n11 - n01) * fx;
        return nx0 + (nx1 - nx0) * fz;
    }

    private static void EvaluateProvinceWeights(int seed, double wx, double wz, out double wSed, out double wMet, out double wIgn)
    {
        double pwx = wx + Noise2D(seed ^ 0x50575831, wx / 480.0, wz / 480.0) * 60.0;
        double pwz = wz + Noise2D(seed ^ 0x50575a31, wx / 480.0, wz / 480.0) * 60.0;
        double fSed = Noise2D(seed ^ 0x50525345, pwx / 960.0, pwz / 960.0);
        double fMet = Noise2D(seed ^ 0x50524d45, pwx / 960.0, pwz / 960.0);
        double fIgn = Noise2D(seed ^ 0x50524947, pwx / 960.0, pwz / 960.0);

        wSed = NoiseMath.Smooth((fSed - Math.Max(fMet, fIgn) + 0.22) / 0.44);
        wMet = NoiseMath.Smooth((fMet - Math.Max(fSed, fIgn) + 0.22) / 0.44);
        wIgn = NoiseMath.Smooth((fIgn - Math.Max(fSed, fMet) + 0.22) / 0.44);
        double sum = wSed + wMet + wIgn;
        if (sum > 1e-6)
        {
            double inv = 1.0 / sum;
            wSed *= inv;
            wMet *= inv;
            wIgn *= inv;
        }
        else
        {
            wSed = wMet = wIgn = 1.0 / 3.0;
        }
    }

    internal static ColumnGeology ComputeColumn(int seed, long wx, long wz)
    {
        EvaluateProvinceWeights(seed, wx, wz, out double wSed, out double wMet, out double wIgn);

        double foldBase = Noise2D(seed ^ 0x464f4c31, wx / 180.0, wz / 180.0) * 0.72
            + Noise2D(seed ^ 0x464f4c32, wx / 78.0, wz / 78.0) * 0.28;
        double secWave = Noise2D(seed ^ 0x464f4c33, wx / 48.0, wz / 48.0);
        float foldOffsetY = (float)(foldBase * (wSed * 44.0 + wMet * 72.0 + wIgn * 32.0) + wMet * secWave * 14.0);
        float metamorphicBandWarp = (float)(Noise2D(seed ^ 0x4d424e44, wx / 220.0, wz / 220.0) * 14.0);

        // Sedimentary Basin: Limestone > -160, Stone -160..-280, Slate -280..-768.
        // Smoothly slopes up and pinches out outside Sedimentary provinces.
        float limestoneMinFoldY = (float)(-160.0 + (1.0 - wSed) * 340.0);
        float slateMaxFoldY = (float)(wSed * -280.0 + wMet * -64.0 + wIgn * -128.0);

        // Large smooth 3D Granite plutons (48..88 wide, ~300 spacing, domain-warped ±14).
        double px = wx + Noise2D(seed ^ 0x50445831, wx / 64.0, wz / 64.0) * 14.0;
        double pz = wz + Noise2D(seed ^ 0x50445a31, wx / 64.0, wz / 64.0) * 14.0;
        long gx0 = Coordinates.FloorDiv((long)Math.Floor(px), PlutonCellSize) - 1;
        long gz0 = Coordinates.FloorDiv((long)Math.Floor(pz), PlutonCellSize) - 1;

        bool hasPluton = false;
        double bestCap = double.NegativeInfinity;
        double bestApex = double.NegativeInfinity;
        double bestU = 99.0;
        double bestAvgR = 30.0;

        for (long gz = gz0; gz <= gz0 + 2; gz++)
        for (long gx = gx0; gx <= gx0 + 2; gx++)
        {
            ulong h = NoiseMath.Hash(seed ^ 0x504c5554, gx, 0, gz);
            double cx = gx * (double)PlutonCellSize + 45.0 + NoiseMath.Unit(h >> 7) * 170.0;
            double cz = gz * (double)PlutonCellSize + 45.0 + NoiseMath.Unit(h >> 19) * 170.0;
            double dx = px - cx;
            double dz = pz - cz;
            if (Math.Abs(dx) > 65.0 || Math.Abs(dz) > 65.0) continue;

            ulong h2 = NoiseMath.Hash(seed ^ 0x504c5532, gx, 0, gz);
            double rx = 28.0 + NoiseMath.Unit(h2) * 17.0;
            double rz = 28.0 + NoiseMath.Unit(h2 >> 17) * 17.0;
            if (Math.Abs(dx) > rx * 1.4 || Math.Abs(dz) > rz * 1.4) continue;

            double u = Math.Sqrt((dx * dx) / (rx * rx) + (dz * dz) / (rz * rz));
            if (u >= 1.38) continue;

            EvaluateProvinceWeights(seed, cx, cz, out double cSed, out double cMet, out double cIgn);
            double chance = Math.Min(0.96, 0.68 + cIgn * 0.28 + cMet * 0.14);
            if (NoiseMath.Unit(h) >= chance) continue;

            double uApex = NoiseMath.Unit(h2 >> 33);
            double ignApex = -16.0 + uApex * 48.0;   // -16 .. +32
            double metApex = -140.0 + uApex * 92.0;  // -140 .. -48
            double sedApex = -220.0 + uApex * 124.0; // -220 .. -96
            double apexY = cIgn * ignApex + cMet * metApex + cSed * sedApex;
            double domeCapY = u < 1.0 ? apexY - (1.0 - Math.Sqrt(1.0 - u * u)) * 85.0 : apexY - 85.0;

            bool prefer = !hasPluton
                || (u < 1.0 && (bestU >= 1.0 || domeCapY > bestCap))
                || (u >= 1.0 && bestU >= 1.0 && u < bestU);
            if (prefer)
            {
                hasPluton = true;
                bestApex = apexY;
                bestCap = domeCapY;
                bestU = u;
                bestAvgR = 0.5 * (rx + rz);
            }
        }

        return new ColumnGeology(
            (float)wSed,
            (float)wMet,
            (float)wIgn,
            foldOffsetY,
            metamorphicBandWarp,
            limestoneMinFoldY,
            slateMaxFoldY,
            hasPluton,
            (float)bestApex,
            (float)bestCap,
            (float)bestU,
            (float)bestAvgR);
    }

    internal static void PrecomputeColumns(int seed, long baseX, long baseZ, Span<ColumnGeology> dest)
    {
        for (int lz = 0; lz < 16; lz++)
        {
            int row = lz * 16;
            long wz = baseZ + lz;
            for (int lx = 0; lx < 16; lx++)
                dest[row + lx] = ComputeColumn(seed, baseX + lx, wz);
        }
    }

    internal static int CollectMarbleLenses(
        int seed,
        long minX, int minY, long minZ,
        long maxX, int maxY, long maxZ,
        Span<MarbleLens> buffer)
    {
        // Only active where foldY can lie in [-384, -128] (accounting for max ~±86 fold offset).
        if (maxY < -470 || minY > -40 || buffer.IsEmpty)
            return 0;

        long cx0 = Coordinates.FloorDiv(minX, MarbleCellX) - 1;
        long cx1 = Coordinates.FloorDiv(maxX, MarbleCellX) + 1;
        int cy0 = (int)Coordinates.FloorDiv(minY, MarbleCellY) - 1;
        int cy1 = (int)Coordinates.FloorDiv(maxY, MarbleCellY) + 1;
        long cz0 = Coordinates.FloorDiv(minZ, MarbleCellZ) - 1;
        long cz1 = Coordinates.FloorDiv(maxZ, MarbleCellZ) + 1;

        int count = 0;
        for (int cy = cy0; cy <= cy1; cy++)
        for (long cz = cz0; cz <= cz1; cz++)
        for (long cx = cx0; cx <= cx1; cx++)
        {
            ulong h = NoiseMath.Hash(seed ^ 0x4d415242, cx, cy, cz);
            if (NoiseMath.Unit(h) >= 0.65) continue;

            ulong h2 = NoiseMath.Hash(seed ^ 0x4d415232, cx, cy, cz);
            float centerX = (float)(cx * MarbleCellX + 4.0 + NoiseMath.Unit(h >> 8) * (MarbleCellX - 8));
            float centerY = (float)(cy * MarbleCellY + 3.0 + NoiseMath.Unit(h >> 20) * (MarbleCellY - 6));
            float centerZ = (float)(cz * MarbleCellZ + 4.0 + NoiseMath.Unit(h >> 32) * (MarbleCellZ - 8));

            float rx = (float)(7.0 + NoiseMath.Unit(h2) * 5.0);
            float ry = (float)(4.5 + NoiseMath.Unit(h2 >> 17) * 3.0);
            float rz = (float)(7.0 + NoiseMath.Unit(h2 >> 34) * 5.0);

            float padRx = rx * 1.2f, padRy = ry * 1.2f, padRz = rz * 1.2f;
            if (centerX + padRx < minX || centerX - padRx > maxX
                || centerY + padRy < minY || centerY - padRy > maxY
                || centerZ + padRz < minZ || centerZ - padRz > maxZ)
                continue;

            if (count < buffer.Length)
                buffer[count++] = new MarbleLens(centerX, centerY, centerZ, rx, ry, rz);
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void StampLavaDistance(
        Span<byte> distSqGrid,
        int boxMinX, int boxMinY, int boxMinZ,
        int sizeX, int sizeY, int sizeZ,
        int lavaLocalX, int lavaLocalY, int lavaLocalZ)
    {
        int x0 = Math.Max(0, lavaLocalX - MaxLavaShellRadius);
        int x1 = Math.Min(sizeX - 1, lavaLocalX + MaxLavaShellRadius);
        int y0 = Math.Max(0, lavaLocalY - MaxLavaShellRadius);
        int y1 = Math.Min(sizeY - 1, lavaLocalY + MaxLavaShellRadius);
        int z0 = Math.Max(0, lavaLocalZ - MaxLavaShellRadius);
        int z1 = Math.Min(sizeZ - 1, lavaLocalZ + MaxLavaShellRadius);
        int _ = boxMinX + boxMinY + boxMinZ;
        int strideY = sizeX * sizeZ;
        for (int y = y0; y <= y1; y++)
        {
            int dy = y - lavaLocalY;
            int dy2 = dy * dy;
            int yOff = y * strideY;
            for (int z = z0; z <= z1; z++)
            {
                int dz = z - lavaLocalZ;
                int dyz2 = dy2 + dz * dz;
                if (dyz2 > 36) continue;
                int zOff = yOff + z * sizeX;
                for (int x = x0; x <= x1; x++)
                {
                    int dx = x - lavaLocalX;
                    int d2 = dyz2 + dx * dx;
                    if (d2 <= 36)
                    {
                        int idx = zOff + x;
                        if (d2 < distSqGrid[idx])
                            distSqGrid[idx] = (byte)d2;
                    }
                }
            }
        }
    }

    private static BlockType ResolveAlpineRock(
        int seed,
        in ColumnGeology col,
        long wx,
        int wy,
        long wz,
        byte lavaDistSq)
    {
        // 1. Lava-contact Basalt shell (2..4 blocks warped).
        if (lavaDistSq <= 36)
        {
            double warp = NoiseMath.Noise(seed ^ 0x4c424153, wx / 7.0, wy / 7.0, wz / 7.0);
            double rBasalt = 3.0 + warp;
            if (lavaDistSq <= rBasalt * rBasalt)
                return RockContent.Basalt;
        }

        // 2. Volcanic Basalt seams / tilted dikes cutting across mountain faces.
        double dikeField = NoiseMath.Noise(seed ^ 0x414c4253, (wx + wy * 0.65) / 26.0, wy / 34.0, (wz - wy * 0.45) / 26.0);
        double dikeMask = NoiseMath.Noise(seed ^ 0x414c424d, wx / 64.0, wy / 64.0, wz / 64.0);
        if (Math.Abs(dikeField) < 0.09 && dikeMask > -0.18)
            return RockContent.Basalt;

        // 3. Granite intrusions (macro pluton dome or cohesive Alpine batholith lobes).
        if (col.HasPluton)
        {
            float distOut;
            if (col.PlutonRadialU < 1.0f)
            {
                distOut = wy <= col.PlutonDomeCapY
                    ? -MathF.Min(col.PlutonDomeCapY - wy, (1.0f - col.PlutonRadialU) * col.PlutonAvgR)
                    : (wy - col.PlutonDomeCapY);
            }
            else
            {
                float dx = (col.PlutonRadialU - 1.0f) * col.PlutonAvgR;
                float dy = MathF.Max(0f, wy - (col.PlutonApexY - 85f));
                distOut = MathF.Sqrt(dx * dx + dy * dy);
            }

            float d = distOut;
            if (distOut < 16f && distOut > -8f)
                d += (float)(NoiseMath.Noise(seed ^ 0x504c5750, wx / 32.0, wy / 32.0, wz / 32.0) * 4.5);

            if (d <= 0f)
                return RockContent.Granite;
        }
        double gNoise = NoiseMath.Noise(seed ^ 0x414c4752, wx / 32.0, wy / 24.0, wz / 32.0)
            + NoiseMath.Noise(seed ^ 0x414c4732, wx / 16.0, wy / 14.0, wz / 16.0) * 0.22;
        if (gNoise > 0.24)
            return RockContent.Granite;

        // 4. Folded Alpine metamorphic Slate & classic Stone strata (never Limestone).
        double alpineFold = Noise2D(seed ^ 0x414c4631, wx / 48.0, wz / 48.0) * 28.0
            + Noise2D(seed ^ 0x414c4632, wx / 22.0, wz / 22.0) * 8.0;
        double strataWave = Math.Sin((wy + alpineFold) * (Math.PI / 20.0));
        return strataWave >= -0.08 ? RockContent.Slate : BlockType.Stone;
    }

    internal static BlockType ResolveVoxel(
        int seed,
        in ColumnGeology col,
        long wx,
        int wy,
        long wz,
        byte lavaDistSq,
        ReadOnlySpan<MarbleLens> lenses,
        bool isAlpineSurface = false)
    {
        if (isAlpineSurface)
            return ResolveAlpineRock(seed, in col, wx, wy, wz, lavaDistSq);

        float foldY = wy + col.FoldOffsetY;

        // D. Base crust (cheap O(1) float check, also needed for contact Marble on Limestone).
        BlockType baseRock;
        if (foldY > col.LimestoneMinFoldY)
        {
            baseRock = RockContent.Limestone;
        }
        else if (foldY <= col.SlateMaxFoldY)
        {
            baseRock = RockContent.Slate;
            if (col.MetamorphicWeight > 0.35f)
            {
                float bandFactor = (float)NoiseMath.Smooth((col.MetamorphicWeight - 0.35) / 0.35);
                float by = foldY + col.MetamorphicBandWarp;
                float hwStone = 8.0f * bandFactor;
                float hwLime = 7.0f * bandFactor;
                if (MathF.Abs(by + 180f) <= hwStone || MathF.Abs(by + 500f) <= hwStone || MathF.Abs(by + 640f) <= hwStone)
                    baseRock = BlockType.Stone;
                else if (MathF.Abs(by + 340f) <= hwLime)
                    baseRock = RockContent.Limestone;
            }
        }
        else
        {
            baseRock = BlockType.Stone;
        }

        // B1. Abyssal Basalt floor below foldY <= -768.
        if (foldY <= -768f)
            return RockContent.Basalt;

        // B2. Lava-contact Basalt shell (2..4 blocks warped) & heat-contact Marble on Limestone.
        if (lavaDistSq <= 36)
        {
            double warp = NoiseMath.Noise(seed ^ 0x4c424153, wx / 7.0, wy / 7.0, wz / 7.0);
            double rBasalt = 3.0 + warp;
            if (lavaDistSq <= rBasalt * rBasalt)
                return RockContent.Basalt;
            if (baseRock == RockContent.Limestone)
            {
                double rMarble = rBasalt + 2.5;
                if (lavaDistSq <= rMarble * rMarble)
                    return RockContent.Marble;
            }
        }

        // B3 & C. Granite pluton domes & contact-metamorphic Marble aureoles on Limestone.
        if (col.HasPluton)
        {
            float distOut;
            if (col.PlutonRadialU < 1.0f)
            {
                distOut = wy <= col.PlutonDomeCapY
                    ? -MathF.Min(col.PlutonDomeCapY - wy, (1.0f - col.PlutonRadialU) * col.PlutonAvgR)
                    : (wy - col.PlutonDomeCapY);
            }
            else
            {
                float dx = (col.PlutonRadialU - 1.0f) * col.PlutonAvgR;
                float dy = MathF.Max(0f, wy - (col.PlutonApexY - 85f));
                distOut = MathF.Sqrt(dx * dx + dy * dy);
            }

            float d = distOut;
            if (distOut < 16f && distOut > -8f)
                d += (float)(NoiseMath.Noise(seed ^ 0x504c5750, wx / 32.0, wy / 32.0, wz / 32.0) * 4.5);

            if (d <= 0f)
                return RockContent.Granite;
            if (d <= 9.5f && baseRock == RockContent.Limestone)
                return RockContent.Marble;
        }

        // B4. Rare cohesive mid-deep metamorphic Marble lenses.
        if (!lenses.IsEmpty && foldY <= -128f && foldY >= -384f && (col.SedimentaryWeight + col.MetamorphicWeight) > 0.55f)
        {
            for (int i = 0; i < lenses.Length; i++)
            {
                ref readonly var lens = ref lenses[i];
                float dx = wx - lens.CenterX;
                float dy = wy - lens.CenterY;
                float dz = wz - lens.CenterZ;
                float distSq = dx * dx * lens.InvRxSq + dy * dy * lens.InvRySq + dz * dz * lens.InvRzSq;
                if (distSq > 1.25f) continue;
                double w = NoiseMath.Noise(seed ^ 0x4d415750, wx / 14.0, wy / 10.0, wz / 14.0) * 0.18;
                if (distSq + w <= 1.0)
                    return RockContent.Marble;
            }
        }

        return baseRock;
    }
}
