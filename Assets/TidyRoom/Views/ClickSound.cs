using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Views
{
    /// <summary>
    /// Raises <see cref="UiKit.Clicked"/> when its <see cref="Button"/> is clicked — the click sound and haptic (GDD v2.0 §9)
    /// for every button, whoever wires its onClick. A pointer handler rather than an onClick listener, so a caller's
    /// <c>onClick.RemoveAllListeners()</c> never silences it; it fires on the same terms as the Button (active, interactable,
    /// left click). Rule #9: EventSystem only.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class ClickSound : MonoBehaviour, IPointerClickHandler
    {
        private Button _button;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (_button == null) _button = GetComponent<Button>();
            if (_button == null || !_button.IsActive() || !_button.IsInteractable()) return;
            UiKit.NotifyClicked();
        }

        /// <summary>Give every Button under <paramref name="root"/> (inactive ones included) a click sound; idempotent.</summary>
        public static void AddUnder(Component root)
        {
            if (root == null) return;
            foreach (var button in root.GetComponentsInChildren<Button>(true))
                Ensure(button);
        }

        public static void Ensure(Button button)
        {
            if (button != null && button.GetComponent<ClickSound>() == null)
                button.gameObject.AddComponent<ClickSound>();
        }
    }
}
