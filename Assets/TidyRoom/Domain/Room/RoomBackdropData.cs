using System;

namespace Game.Domain
{
    /// <summary>
    /// The painted backdrop of one level, as the art board exports it (schema <see cref="Schema"/>) and as it is stored in
    /// Resources/Backgrounds/levelNN.json. Kept apart from the level file so new art never changes a level's stamp (a saved
    /// attempt stays playable). Plain fields so JsonUtility can read it.
    /// </summary>
    [Serializable]
    public sealed class RoomBackdropFile
    {
        public const string Schema = "tidyroom-backdrop/v1";

        public string schema;
        public int level;

        /// <summary>Drawn in array order, all under the items: a later layer lies on an earlier one.</summary>
        public BackdropLayerData[] layers;

        /// <summary>How far the player may zoom in on this room, as a multiple of its normal size (the art board's "Zoom tối
        /// đa"); 1 (or 0, an older file) means no zoom. Zooming out only returns to the normal size.</summary>
        public float maxZoom = 1f;

        /// <summary><see cref="maxZoom"/> as the game should use it: 1 to <see cref="ZoomCeiling"/>.</summary>
        public float MaxZoom => maxZoom > 1f ? Math.Min(maxZoom, ZoomCeiling) : 1f;

        public const float ZoomCeiling = 4f;

        /// <summary>The safe area (the art board's yellow frame) in room units: centre x, centre y (from the room's centre, y up),
        /// width, height. Empty (an older file, or the artist kept the whole room) means the whole room. A zoomed-in view may
        /// pan until this area's edge meets the screen's edge.</summary>
        public float[] safe = Array.Empty<float>();

        /// <summary>How far, in room units, the safe area's top rises past <see cref="safe"/>, up behind the tray and the boxes.
        /// The room is still scaled by <see cref="safe"/> alone; the player can look and place items up there. 0 = none.</summary>
        public float safeOver;

        /// <summary><see cref="safeOver"/> as the game should use it.</summary>
        public float SafeOver => safeOver > 0f && !float.IsInfinity(safeOver) ? safeOver : 0f;

        /// <summary>Boxes open when the level starts, as the board set it: 3, or 0 for the usual 2. The game does not read it here:
        /// <see cref="RoomLayout.Build"/> puts it in the level file (<see cref="LevelData.openBoxes"/>).</summary>
        public int openBoxes;

        /// <summary>True with the safe area when the file names a usable one.</summary>
        public bool TryGetSafe(out float x, out float y, out float width, out float height)
        {
            x = y = width = height = 0f;
            if (safe == null || safe.Length != 4 || !(safe[2] > 0f) || !(safe[3] > 0f)) return false;
            x = safe[0]; y = safe[1]; width = safe[2]; height = safe[3];
            return !float.IsNaN(x) && !float.IsNaN(y) && !float.IsInfinity(x) && !float.IsInfinity(y) && !float.IsInfinity(width) && !float.IsInfinity(height);
        }
    }

    /// <summary>One picture of the backdrop, in the level file's room units: centre from the room's centre (x right, y up),
    /// drawn size, degrees counter-clockwise, mirrored left to right before it is turned.</summary>
    [Serializable]
    public sealed class BackdropLayerData
    {
        /// <summary>The sprite's name in Resources/Backgrounds, without extension.</summary>
        public string sprite;
        public float x;
        public float y;
        public float width;
        public float height;
        public float rot;
        public bool flip;
    }
}
