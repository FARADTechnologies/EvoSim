using System.Numerics;

namespace EvoSim.Core.Brains
{
    /// <summary>What an animal is doing; the renderer maps this to an animation.</summary>
    public enum Activity : byte
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Graze = 3,
        Drink = 4,
        Hunt = 5,
        Flee = 6,
        Rest = 7,
    }

    /// <summary>A brain's decision for the current tick.</summary>
    public struct Intent
    {
        /// <summary>Desired direction of travel (normalised, or zero to stand still).</summary>
        public Vector2 Direction;

        /// <summary>0 = stand, 1 = the animal's walking speed, above 1 moves towards its running speed.</summary>
        public float Pace;

        public Activity Activity;
    }

    /// <summary>
    /// Decision-making for one species. Brains read the world and write an intent;
    /// they never move animals or change energy themselves, so any brain (needs-based,
    /// evolved network, connectome-derived) plugs into the same systems.
    /// </summary>
    public interface IBrain
    {
        void Think(World world, int index, ref Intent intent);
    }
}
