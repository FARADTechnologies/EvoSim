namespace EvoSim.Core.Systems
{
    /// <summary>
    /// Carcasses lose meat to scavengers that are not simulated (ravens, eagles, coyotes,
    /// bears all feed at Yellowstone wolf kills) and to spoilage: a third a day, so a kill
    /// the pack leaves is mostly gone within a few days.
    /// </summary>
    public sealed class CarcassSystem : ISimSystem
    {
        public const float LossPerDay = 0.33f;
        public const float MinimumKg = 1f;

        public void Step(World world, float dt) =>
            world.Carcasses.Decay(LossPerDay * dt / 86400f, MinimumKg);
    }
}
