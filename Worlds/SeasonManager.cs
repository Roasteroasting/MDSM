using System;

namespace MDSM.Worlds;

public enum SeasonsMode : byte { Off, On, NuclearWinter }
public enum Season : byte { Spring, Summer, Autumn, Winter }
public enum SeasonProfile : byte { Summer, Spring, Autumn, Winter, NuclearWinter }

public sealed class SeasonManager
{
    internal const double WinterCropRate = .25;
    internal const double WinterYieldRate = .5;
    internal const double WinterFeedChance = .65;
    internal const double WinterBreedingChance = .5;
    private double _untilRefresh;
    private Season? _override;
    internal event Action<SeasonProfile> Changed;
    public SeasonsMode Mode { get; }
    public Season Current { get; private set; }
    public Season? Override => _override;
    public SeasonProfile Profile => Mode == SeasonsMode.Off
        ? SeasonProfile.Summer
        : Mode == SeasonsMode.NuclearWinter
            ? SeasonProfile.NuclearWinter
            : Current switch
            {
                Season.Spring => SeasonProfile.Spring,
                Season.Autumn => SeasonProfile.Autumn,
                Season.Winter => SeasonProfile.Winter,
                _ => SeasonProfile.Summer
            };
    internal bool Winter => Current == Season.Winter;

    internal SeasonManager(SeasonsMode mode)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
        Refresh(mode==SeasonsMode.On?DateTime.Today:default);
    }

    internal void Tick(double elapsed)
    {
        if (Mode != SeasonsMode.On || _override.HasValue || (_untilRefresh -= elapsed) > 0) return;
        _untilRefresh = 1;
        Refresh(DateTime.Today);
    }

    internal void Refresh(DateTime localDate)
    {
        SeasonProfile previous = Profile;
        Current = _override ?? Resolve(Mode, localDate);
        if (Profile != previous) Changed?.Invoke(Profile);
    }

    internal bool TryOverride(Season season)
    {
        if (Mode != SeasonsMode.On) return false;
        SeasonProfile previous = Profile;
        _override = Current = season;
        if (Profile != previous) Changed?.Invoke(Profile);
        return true;
    }

    internal bool ClearOverride()
    {
        if (Mode != SeasonsMode.On) return false;
        SeasonProfile previous = Profile;
        _override = null;
        _untilRefresh = 0;
        Current = Resolve(Mode, DateTime.Today);
        if (Profile != previous) Changed?.Invoke(Profile);
        return true;
    }

    internal void RestoreOverride(Season? seasonOverride)
    {
        if (!seasonOverride.HasValue) return;
        if (!Enum.IsDefined(seasonOverride.Value))
            throw new System.IO.InvalidDataException("Invalid season override.");
        if (Mode != SeasonsMode.On) return;
        SeasonProfile previous = Profile;
        _override = Current = seasonOverride.Value;
        if (Profile != previous) Changed?.Invoke(Profile);
    }

    internal void ApplyRemote(Season season)
    {
        if (Mode != SeasonsMode.On || !Enum.IsDefined(season)) return;
        SeasonProfile previous = Profile;
        Current = season;
        if (Profile != previous) Changed?.Invoke(Profile);
    }

    internal static Season Resolve(SeasonsMode mode, DateTime localDate)
    {
        if (mode == SeasonsMode.Off) return Season.Summer;
        if (mode == SeasonsMode.NuclearWinter) return Season.Winter;
        int date = localDate.Month * 100 + localDate.Day;
        return date switch
        {
            >= 320 and < 620 => Season.Spring,
            >= 620 and < 920 => Season.Summer,
            >= 920 and < 1220 => Season.Autumn,
            _ => Season.Winter
        };
    }

    internal static int WinterYield(int quantity) => (int)Math.Ceiling(quantity*WinterYieldRate);
}
