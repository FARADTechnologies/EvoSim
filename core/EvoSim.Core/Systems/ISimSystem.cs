namespace EvoSim.Core.Systems
{
    /// <summary>One stage of a tick. Systems run in a fixed order over all living animals.</summary>
    public interface ISimSystem
    {
        void Step(World world, float dt);
    }
}
