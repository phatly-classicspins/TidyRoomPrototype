using System;
using Game.Domain;

namespace Game.Editor
{
    /// <summary>level-specs.json: the numbers of GDD section 4.1, one entry per level.</summary>
    [Serializable]
    public sealed class LevelSpecFile
    {
        public string source;
        public LevelSpec[] levels;
    }

    [Serializable]
    public sealed class LevelSpec
    {
        public int level;
        public string label;
        public string room;

        /// <summary>How many items the reference solution sends to the tray.</summary>
        public int trayPicks;
        public string[] types;
        public BoxData[] boxes;

        /// <summary>Cabinets to stand in the generated room (designer GDD 1.4), empty for none.</summary>
        public DrawerSpot[] drawers;

        /// <summary>Tray places that start locked (designer GDD 1.4): boxes to clear for each, smallest first; empty for none.</summary>
        public int[] lockedSlots;

        /// <summary>How many pairs of neighbours to tie together (designer GDD 1.4).</summary>
        public int tiedPairs;
    }
}
