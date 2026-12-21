using UnityEngine;
namespace Game.Views
{
    public sealed class HardLevelBorderPulse : MonoBehaviour
    {
        [SerializeField] private CanvasGroup _edge;
        [SerializeField] private AnimationCurve _envelope;
        [SerializeField] private float _soundDuration = 2.04f;
        public float Duration => _soundDuration;
        public void SetTime(float seconds)
        {
            if (_edge != null && _envelope != null) _edge.alpha = _envelope.Evaluate(seconds);
        }
    }
}
