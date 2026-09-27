using EvoSim.Core.Animals;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace EvoSim.Unity
{
    /// <summary>
    /// Commands the Unity CLI can call on a running editor or development build, so the
    /// simulation can be inspected and steered from scripts and tests.
    /// </summary>
    public static class EvoSimCommands
    {
        [CliCommand("evosim_status", "Report the running EvoSim simulation: tick, simulated time, populations, standing forage, time scale, frame rate and CPU/GPU frame times.", Tags = new[] { "evosim" })]
        static object Status()
        {
            var host = Object.FindFirstObjectByType<SimulationHost>();
            if (host == null || host.World == null)
                return new { running = false, reason = "No SimulationHost is active; enter play mode in the LamarValley scene." };

            var world = host.World;
            // Frame timings lag a few frames behind; zeros mean the platform does not report them.
            FrameTimingManager.CaptureFrameTimings();
            var timings = new FrameTiming[1];
            FrameTimingManager.GetLatestTimings(1, timings);
            return new
            {
                running = true,
                tick = world.Tick,
                simulatedSeconds = world.TimeSeconds,
                elk = world.Animals.CountAlive(Species.Elk),
                wolves = world.Animals.CountAlive(Species.Wolf),
                forageTonnes = System.Math.Round(world.Forage.TotalKilograms() / 1000.0, 2),
                timeScale = host.TimeScale,
                fps = Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)),
                cpuMainMs = System.Math.Round(timings[0].cpuMainThreadFrameTime, 2),
                cpuRenderMs = System.Math.Round(timings[0].cpuRenderThreadFrameTime, 2),
                gpuMs = System.Math.Round(timings[0].gpuFrameTime, 2),
            };
        }

        [CliCommand("evosim_set_timescale", "Set how many simulated seconds pass per real second (0 pauses the simulation).", Tags = new[] { "evosim" })]
        static object SetTimeScale([CliArg("scale", "Simulated seconds per real second, 0-200.", Required = true)] float scale)
        {
            var host = Object.FindFirstObjectByType<SimulationHost>();
            if (host == null) return new { success = false, error = "No SimulationHost is active." };
            host.TimeScale = Mathf.Clamp(scale, 0f, 200f);
            return new { success = true, timeScale = host.TimeScale };
        }
    }
}
