using System.Diagnostics;

namespace MDSM.Core;

// CPU submission costs, not GPU timings. No readbacks, file I/O or per-frame strings.
public sealed class FrameDiagnostics
{
    private long _updateAllocations;
    private long _shadowWindowStart;
    private int _shadowWindowCount;
    public double UpdateMilliseconds { get; private set; }
    public double DrawMilliseconds { get; private set; }
    public double ShadowMilliseconds { get; private set; }
    public double TerrainMilliseconds { get; private set; }
    public double WaterMilliseconds { get; private set; }
    public double MobsMilliseconds { get; private set; }
    public double ParticlesMilliseconds { get; private set; }
    public double PostMilliseconds { get; private set; }
    public double UiMilliseconds { get; private set; }
    public int ChunksDrawn { get; set; }
    public int PassiveMobs { get; set; }
    public int BirdMobs { get; set; }
    public int HostileMobs { get; set; }
    public int MobsDrawn { get; set; }
    public int MobDrawCalls { get; set; }
    public int ShadowRebuildsPerSec { get; private set; }
    public long AllocatedBytes { get; private set; }
    public int DrawCalls { get; set; }
    public long Triangles { get; set; }
    public int Mobs { get; set; }
    public int Items { get; set; }
    public int FallingBlocks { get; set; }
    public long DynamicBufferBytes { get; set; }
    public void Update(long start, long allocations)
    {
        UpdateMilliseconds += (Stopwatch.GetElapsedTime(start).TotalMilliseconds - UpdateMilliseconds) * .1;
        _updateAllocations = allocations;
    }
    public void Draw(long start, long allocations)
    {
        DrawMilliseconds += (Stopwatch.GetElapsedTime(start).TotalMilliseconds - DrawMilliseconds) * .1;
        AllocatedBytes = _updateAllocations + allocations;
    }
    public void RecordDrawBreakdown(double shadowMs, double terrainMs, double waterMs, double mobsMs,
        double particlesMs, double postMs, double uiMs, bool shadowRendered, long nowTicks)
    {
        ShadowMilliseconds += (shadowMs - ShadowMilliseconds) * .1;
        TerrainMilliseconds += (terrainMs - TerrainMilliseconds) * .1;
        WaterMilliseconds += (waterMs - WaterMilliseconds) * .1;
        MobsMilliseconds += (mobsMs - MobsMilliseconds) * .1;
        ParticlesMilliseconds += (particlesMs - ParticlesMilliseconds) * .1;
        PostMilliseconds += (postMs - PostMilliseconds) * .1;
        UiMilliseconds += (uiMs - UiMilliseconds) * .1;
        if (_shadowWindowStart == 0) _shadowWindowStart = nowTicks;
        if (shadowRendered) _shadowWindowCount++;
        long elapsedTicks = nowTicks - _shadowWindowStart;
        if (elapsedTicks >= Stopwatch.Frequency)
        {
            ShadowRebuildsPerSec = _shadowWindowCount;
            _shadowWindowCount = 0;
            _shadowWindowStart = nowTicks;
        }
    }
}
