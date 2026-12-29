using Game.Views;

namespace Game.Presentation
{
    /// <summary>The painted backdrop of each level, as the artist placed it on the art board. A port so the presenter never
    /// knows where the pictures are stored; the Infrastructure adapter reads them off the player build.</summary>
    public interface IRoomBackdrops
    {
        /// <summary>Level <paramref name="level"/>'s pictures, bottom first; empty when it has none yet (the stand-in is drawn).</summary>
        RoomBackdropLayer[] For(int level);

        /// <summary>How far the player may zoom in on level <paramref name="level"/>'s room (the art board's "Zoom tối đa");
        /// 1 when it may not.</summary>
        float MaxZoom(int level);

        /// <summary>Level <paramref name="level"/>'s safe area in room units (centre from the room's centre, y up), or a zero-size
        /// rect for the whole room.</summary>
        UnityEngine.Rect SafeArea(int level);

        /// <summary>How far that safe area's top rises behind the tray, room units; it never changes the room's scale.</summary>
        float SafeOver(int level);

        /// <summary>The size and height of the boxes, the tray and the boosters on every level, as the art board set them.</summary>
        Game.Domain.BoardUiFile Ui { get; }
    }
}
