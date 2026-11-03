using System;
using EvoSim.Core.Brains;

namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Animals whose intent is <see cref="Activity.Drink"/> and that stand at the water's
    /// edge refill their water reserve. Large mammals drink fast: about 0.06 % of body
    /// mass per second, so an elk takes in 0.15 L/s and fills up in a few minutes.
    /// </summary>
    public sealed class DrinkingSystem : ISimSystem
    {
        public const float LitresPerKgPerSecond = 0.0006f;
        public const float ReachMeters = 3f;

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i) || a.Intent[i].Activity != Activity.Drink) continue;
                if (a.WaterLitres[i] >= a.WaterCapacity[i]) continue;
                if (!world.Water.CanDrink(a.Position[i], ReachMeters)) continue;
                a.WaterLitres[i] = Math.Min(a.WaterCapacity[i], a.WaterLitres[i] + LitresPerKgPerSecond * a.MassKg[i] * dt);
            }
        }
    }
}
