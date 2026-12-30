using System;
using UnityEngine;

namespace Game.Views
{
    /// <summary>One item as the controller decided it: its picture, its name and where it lies in the room (room units from
    /// the room's centre, as in the level file). Items are drawn in order, a later one on top.</summary>
    public struct RoomItemVisual
    {
        public string Name;
        public Sprite Sprite;
        public float X, Y, Angle;
        /// <summary>Size against the picture: 1 draws the sprite as it is.</summary>
        public float Scale;
        /// <summary>False: it has left the room already (a resumed attempt).</summary>
        public bool InRoom;
        /// <summary>The artist's own picture rather than a stand-in silhouette: it carries no name label, and
        /// <see cref="Mirror"/> flips it left to right.</summary>
        public bool Painted;
        public bool Mirror;
    }

    /// <summary>One cabinet: its pictures (same size, laid on each other: the body closed and open, the
    /// pulled-out drawer behind and before its item, and where that drawer can be seen as it slides), where it stands, and the run of
    /// <see cref="RoomVisual.Items"/> that starts inside it.</summary>
    public struct DrawerVisual
    {
        public Sprite Closed, Open, Inner, Front, Mask;
        public float X, Y, Scale;
        public bool Flip;
        public int First, Count;
    }

    /// <summary>One painted picture under the items, in room units from the room's centre, as the art board placed it.</summary>
    public struct RoomBackdropLayer
    {
        public Sprite Sprite;
        /// <summary>Optional level art presets; null keeps the normal prefab appearance.</summary>
        public Material BackdropMaterial, ItemMaterial;
        public float X, Y, Width, Height, Angle;
        public bool Flip;
    }

    /// <summary>The room: its size, its painted backdrop if the level has one, and otherwise the tint its stand-in walls and
    /// rug take (0..1 hue).</summary>
    public struct RoomVisual
    {
        public float Width, Height, Hue;
        public RoomBackdropLayer[] Backdrop;

        /// <summary>How far the player may pinch the room larger, as a multiple of its fitted size; 1 (or less) for not at all.</summary>
        public float MaxZoom;

        /// <summary>Where a zoomed view may pan, in room units (centre-origin, y up); zero size for the whole room.</summary>
        public Rect Safe;

        /// <summary>How far the safe area's top rises past <see cref="Safe"/>, behind the tray; the room is not scaled by it.</summary>
        public float SafeOver;
        public RoomItemVisual[] Items;
        public DrawerVisual[] Drawers;
        /// <summary>Items tied two by two, by index.</summary>
        public (int A, int B)[] Pairs;
    }

    /// <summary>One box on screen. <see cref="CountLabel"/> turns how many items lie in it into its label ("2/5");
    /// <see cref="Icon"/> is one of its items' pictures, so a player who cannot place the name still knows what to look for.</summary>
    public sealed class BoxVisual
    {
        public readonly int Id, Filled, Capacity;
        public readonly string Name;
        public readonly Sprite Icon;
        public readonly Func<int, string> CountLabel;

        public BoxVisual(int id, string name, Sprite icon, int filled, int capacity, Func<int, string> countLabel)
        {
            Id = id; Name = name; Icon = icon; Filled = filled; Capacity = capacity; CountLabel = countLabel;
        }
    }
}
