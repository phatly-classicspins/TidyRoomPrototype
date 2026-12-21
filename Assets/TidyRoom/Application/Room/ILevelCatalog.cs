using Game.Domain;

namespace Game.Application
{
    /// <summary>
    /// The shipped levels, by 1-based number. A port so the screen controller never knows where levels are stored; the
    /// Infrastructure adapter reads the level files off the player build.
    /// </summary>
    public interface ILevelCatalog
    {
        /// <summary>How many levels ship.</summary>
        int Count { get; }

        /// <summary>Level <paramref name="number"/> (1..<see cref="Count"/>).</summary>
        LevelData GetLevel(int number);

        /// <summary>Changes whenever the level's file changes: a saved attempt is only replayed on the level it was played on.</summary>
        string Stamp(int number);
    }
}
