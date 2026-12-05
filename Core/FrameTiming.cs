using System;
using System.Diagnostics;
using System.Threading;

namespace MDSM.Core;

// Presentation pacing is separate from simulation. Sleep rather than spin while capped.
internal sealed class FrameLimiter
{
    public const int MenuUncappedFps = 120;
    public const int UnfocusedFps = 30;
    public const int UnfocusedMultiplayerFps = 60;

    private double _deadline;
    private int _lastFps;

    internal static int? ResolveTargetFps(GameSettings settings, bool inGameplay = true, bool isActive = true, bool multiplayerActive = false)
    {
        if (!isActive)
        {
            int backgroundCap = multiplayerActive ? UnfocusedMultiplayerFps : UnfocusedFps;
            return settings.EffectiveFps is int userCap ? Math.Min(userCap, backgroundCap) : backgroundCap;
        }
        if (settings.VSync) return null;
        if (settings.EffectiveFps is int cap) return cap;
        return inGameplay ? null : MenuUncappedFps;
    }

    public void Wait(GameSettings settings, bool inGameplay = true, bool isActive = true, bool multiplayerActive = false)
    {
        if (ResolveTargetFps(settings, inGameplay, isActive, multiplayerActive) is not int fps) { _deadline = 0; _lastFps = 0; return; }
        long now = Stopwatch.GetTimestamp();
        double period = Stopwatch.Frequency / (double)fps;
        if (_lastFps != fps || _deadline == 0) _deadline = now;
        _lastFps = fps;
        _deadline += period;
        // Carry small sleep overshoots forward to preserve the requested average rate.
        // Rebase after a slow frame, rather than rendering a burst to catch up.
        if (now - _deadline > period) _deadline = now;
        double remaining;
        while ((remaining = _deadline - Stopwatch.GetTimestamp()) > 0)
            Thread.Sleep(Math.Max(1, (int)Math.Ceiling(remaining * 1000.0 / Stopwatch.Frequency)));
    }
}

public sealed class SimulationClock
{
    public const double StepSeconds = 1.0 / 120;
    private double _remaining;
    public float Fraction => (float)Math.Clamp(_remaining / StepSeconds, 0, 1);
    public void Reset() => _remaining = 0;
    public int Advance(double elapsed)
    {
        if (!double.IsFinite(elapsed) || elapsed <= 0) return 0;
        _remaining += elapsed;
        int steps = (int)Math.Floor((_remaining + 1e-9) / StepSeconds);
        _remaining = Math.Max(0, _remaining - steps * StepSeconds);
        return steps;
    }
}
