using EvoSim.Core.Animals;

namespace EvoSim.Core.Systems
{
    /// <summary>Advances age; animals past their species' lifespan die of old age.</summary>
    public sealed class AgingSystem : ISimSystem
    {
        public const float SecondsPerYear = 365.25f * 24f * 3600f;

        public void Step(World world, float dt)
        {
            var a = world.Animals;
            for (int i = 0; i < a.Count; i++)
            {
                if (!a.IsAlive(i)) continue;
                a.AgeSeconds[i] += dt;
                if (a.AgeSeconds[i] > world.Profile(a.Species[i]).LifespanYears * SecondsPerYear)
                    a.Kill(i, DeathCause.OldAge);
            }
        }
    }
}
