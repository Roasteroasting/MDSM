using System;
using System.IO;

namespace MDSM.Entities;

public readonly record struct MobRespawnState(MobSpecies Species, double RemainingSeconds, MDSM.Worlds.Point3? Home=null);

// Per-world intended counts, separate from the live entities and their temporary AI state.
public sealed record MobPopulationState(int[] Targets, MobRespawnState[] Pending)
{
    public static int[] LivingCounts(ReadOnlySpan<PigState> pigs, ReadOnlySpan<MobState> others)
    {
        var counts = new int[MobDefinitions.TotalSpeciesCount];foreach(var pig in pigs)if(!pig.Bred)counts[0]++;
        foreach (MobState mob in others)
        {
            if (!MobDefinitions.IsPassive(mob.Species) || mob.Species == MobSpecies.Pig) throw new InvalidDataException("Invalid non-pig species.");
            if(!mob.Bred)counts[(int)mob.Species]++;
        }
        return counts;
    }
    public static MobPopulationState FromLiving(ReadOnlySpan<PigState> pigs, ReadOnlySpan<MobState> others) =>
        new(LivingCounts(pigs, others), Array.Empty<MobRespawnState>());

    public void Validate(ReadOnlySpan<int> living)
    {
        if (Targets == null || (Targets.Length != MobDefinitions.LegacyPassiveCount && Targets.Length != MobDefinitions.LegacyWildlifeCount && Targets.Length != MobDefinitions.TotalSpeciesCount)
            || Pending == null || Pending.Length > PassiveMobPopulation.MaximumMobs
            || (living.Length != MobDefinitions.LegacyPassiveCount && living.Length != MobDefinitions.LegacyWildlifeCount && living.Length != MobDefinitions.TotalSpeciesCount))
            throw new InvalidDataException("Invalid population metadata layout.");
        Span<int> pendingCounts = stackalloc int[MobDefinitions.TotalSpeciesCount];
        foreach (MobRespawnState respawn in Pending)
        {
            if (!MobDefinitions.IsPassive(respawn.Species) || !double.IsFinite(respawn.RemainingSeconds)
                || respawn.RemainingSeconds < 0 || respawn.RemainingSeconds > PassiveMobPopulation.MaximumRespawnSeconds)
                throw new InvalidDataException("Invalid pending mob respawn.");
            pendingCounts[(int)respawn.Species]++;
        }
        int total = 0;
        for (int i = 0; i < MobDefinitions.TotalSpeciesCount; i++)
        {
            int target = i < Targets.Length ? Targets[i] : 0;
            int live = i < living.Length ? living[i] : 0;
            if (target < 0 || target > PassiveMobPopulation.MaximumMobs || live < 0
                || live + pendingCounts[i] != target) throw new InvalidDataException("Population targets do not match living and pending mobs.");
            total += target;
        }
        if (total > PassiveMobPopulation.MaximumMobs) throw new InvalidDataException("Population target exceeds the shared limit.");
    }
}
