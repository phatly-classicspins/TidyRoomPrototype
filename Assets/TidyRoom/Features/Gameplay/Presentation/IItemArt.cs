using UnityEngine;

namespace Game.Presentation
{
    /// <summary>The artist's own item pictures, sent from the art board. A port so the presenter never knows where they are
    /// stored; the Infrastructure adapter reads them off the player build.</summary>
    public interface IItemArt
    {
        /// <summary>The picture for art key <paramref name="key"/> (<see cref="Game.Domain.ItemArt.Key"/>), one pixel per room
        /// unit, readable for taps; null while it has none (the stand-in silhouette is drawn).</summary>
        Sprite For(string key);
    }
}
