namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Lets grazed forage grow back. Regrowth is slow (a few per cent a day), so it runs
    /// once per simulated minute over the whole field instead of every tick.
    /// </summary>
    public sealed class ForageSystem : ISimSystem
    {
        public const float UpdateSeconds = 60f;

        int _ticksSinceUpdate;

        public void Step(World world, float dt)
        {
            _ticksSinceUpdate++;
            float elapsed = _ticksSinceUpdate * dt;
            if (elapsed < UpdateSeconds) return;
            world.Forage.Regrow(elapsed, world.Config.ForageRegrowthPerDay);
            _ticksSinceUpdate = 0;
        }
    }
}
