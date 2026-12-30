using UnityEngine;

namespace Game.Views
{
    /// <summary>Shared authored art for Hint, Magnet and Extra Basket on every UI surface.</summary>
    public sealed class BoosterIconSet : ScriptableObject
    {
        [SerializeField] private Sprite _hint, _magnet, _extraBasket;
        public Sprite Icon(int index) => index == 0 ? _hint : index == 1 ? _magnet : _extraBasket;
    }
}
