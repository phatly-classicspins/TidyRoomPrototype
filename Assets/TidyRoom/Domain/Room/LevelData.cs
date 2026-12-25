using System;

namespace Game.Domain
{
    public enum LevelDifficulty { Normal, Hard, SuperHard }

    /// <summary>One level as stored in Resources/Levels. Plain fields so JsonUtility can read it.</summary>
    [Serializable]
    public sealed class LevelData
    {
        public int level;
        public string label;
        public string room;

        /// <summary>Seconds the config allows. Kept with the level but not used: the game has no timer (GDD §2).</summary>
        public int timeLimit;
        public float roomWidth;
        public float roomHeight;
        public TypeData[] types;

        /// <summary>Drawn in array order: a later item lies on top of an earlier one.</summary>
        public ItemData[] items;

        /// <summary>Cabinets that hold some of the items (designer GDD 1.4 Drawer); none in most levels.</summary>
        public DrawerData[] drawers = Array.Empty<DrawerData>();

        /// <summary>Fixed queue. The first <see cref="OpenBoxes"/> are open when the level starts.</summary>
        public BoxData[] boxes;

        public const int BaseOpenBoxes = 2, MaxOpenBoxes = 3;

        /// <summary>Boxes open from the start (the art board's "Số giỏ mở sẵn"): 3, or 0 for the usual 2. The locked place and
        /// the Extra Basket's come after them, so a level with 3 can show 5.</summary>
        public int openBoxes;
        public int OpenBoxes => openBoxes == 0 ? BaseOpenBoxes : Math.Min(MaxOpenBoxes, Math.Max(BaseOpenBoxes, openBoxes));

        /// <summary>Items tied two by two (designer GDD 1.4 Tied pair); none in most levels.</summary>
        public PairData[] pairs = Array.Empty<PairData>();

        /// <summary>Tray places that start locked (designer GDD 1.4 Locked slot), one number each: how many boxes must be cleared to
        /// open it, smallest first. They are the last of the base tray's places; none in most levels.</summary>
        public int[] lockedSlots = Array.Empty<int>();

        /// <summary>Items lying on item i are covers[coverStart[i] .. coverStart[i + 1] - 1].</summary>
        public int[] coverStart;
        public int[] covers;

        /// <summary>A pick order that wins with the base tray (<see cref="LevelState.BaseTraySlots"/>) and no help.</summary>
        public int[] solution;
        public int trayPicks;
        public int trayPeak;

        /// <summary>The label as the game uses it: the banner before the level, the Play button and the win's coins.</summary>
        public LevelDifficulty Difficulty =>
            label == "Super Hard" ? LevelDifficulty.SuperHard : label == "Hard" ? LevelDifficulty.Hard : LevelDifficulty.Normal;
    }

    [Serializable]
    public sealed class TypeData
    {
        public string name;
        public string shape;
        public float hue;

        /// <summary>The type's number in the item catalog, 0 for a generated level. Real art will be looked up by it.</summary>
        public int id;

        /// <summary>The art board library group this type is, when the board added it ("g_snacks"); empty otherwise, and then
        /// <see cref="ItemArt.Group"/> derives it from <see cref="id"/> or <see cref="name"/>.</summary>
        public string group = "";
    }

    [Serializable]
    public sealed class ItemData
    {
        public int type;
        public float x;
        public float y;
        public float rot;
        public int variant;

        /// <summary>Size against the type's picture; 0 in an old file counts as 1.</summary>
        public float scale = 1f;

        /// <summary>Mirrored left to right before it is turned by <see cref="rot"/>.</summary>
        public bool flip;

        /// <summary>The picture the config names ("12-2": type 12, picture 2), empty for a generated level.</summary>
        public string art = "";

        public float Scale => scale > 0f ? scale : 1f;
    }

    /// <summary>A cabinet: items[first .. first + count - 1] are inside, bottom first, so the last one still there is on top.
    /// Each is covered by those above it and by whatever lies on the cabinet; the cabinet itself lies where its items are in the
    /// drawing order. x, y, scale and flip place its picture.</summary>
    [Serializable]
    public sealed class DrawerData
    {
        public float x;
        public float y;
        public float scale = 1f;
        public bool flip;
        public int first;
        public int count;

        public float Scale => scale > 0f ? scale : 1f;
    }

    /// <summary>Two items, by index, that are picked together while both are in the room.</summary>
    [Serializable]
    public sealed class PairData
    {
        public int a;
        public int b;
    }

    [Serializable]
    public sealed class BoxData
    {
        public int type;
        public int count;
    }
}
