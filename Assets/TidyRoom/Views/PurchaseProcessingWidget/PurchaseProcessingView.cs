using ClassicSpins.PrototypeFramework.Views;
using TMPro;
using UnityEngine;
namespace Game.Views
{
    public sealed class PurchaseProcessingView : WidgetViewBase
    {
        [SerializeField] private RectTransform _spinner;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private float _degreesPerSecond = 240f;
        public void SetMessage(string message) => _label.text = message;
        private void Update()
        {
            if (_spinner != null) _spinner.Rotate(0f, 0f, -_degreesPerSecond * Time.unscaledDeltaTime);
        }
    }
}
