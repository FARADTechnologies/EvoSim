namespace EvoSim.Core.Systems
{
    /// <summary>Asks each animal's species brain for an intent.</summary>
    public sealed class BrainSystem : ISimSystem
    {
        public void Step(World world, float dt)
        {
            var animals = world.Animals;
            for (int i = 0; i < animals.Count; i++)
            {
                if (!animals.IsAlive(i)) continue;
                world.Brain(animals.Species[i]).Think(world, i, ref animals.Intent[i]);
            }
        }
    }
}
