using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    // Bounded uGUI celebration, authored around the heading on the screen's own canvas.
    public sealed class ExcellentFireworksView : MonoBehaviour
    {
        [SerializeField] private RectTransform[] bursts;
        [SerializeField] private float radius = 170f;
        [SerializeField] private float duration = .85f;
        [SerializeField] private float stagger = .38f;
        [Header("Twin paper fountains")]
        [SerializeField] private RectTransform[] paperEmitters;
        [SerializeField] private float paperFlightSeconds = 2.6f;
        [SerializeField] private float paperGravity = 1050f;
        [SerializeField] private Vector2 paperUpSpeed = new Vector2(1100f, 1450f);
        [SerializeField] private Vector2 paperSideSpeed = new Vector2(180f, 300f);
        [SerializeField] private float burstDelay = .65f;
        private Sequence sequence;

        /// <summary>How long one <see cref="Play"/> runs, from the first burst to the last spark fading out.</summary>
        public float Duration => Mathf.Max(
            bursts == null || bursts.Length == 0 ? 0f : burstDelay + (bursts.Length - 1) * stagger + .12f + duration,
            paperEmitters == null || paperEmitters.Length == 0 ? 0f : .51f + paperFlightSeconds);

        public void Play()
        {
            Stop();
            sequence = DOTween.Sequence().SetUpdate(true);
            PlayPaperFountains();
            for (int b = 0; bursts != null && b < bursts.Length; b++)
            {
                if (bursts[b] == null) continue;
                int count = bursts[b].childCount;
                for (int j = 0; j < count; j++)
                {
                    var rect = bursts[b].GetChild(j) as RectTransform;
                    var group = rect.GetComponent<CanvasGroup>();
                    float angle = (j * 360f / count + b * 17f) * Mathf.Deg2Rad;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    rect.anchoredPosition = Vector2.zero;
                    rect.localScale = Vector3.zero;
                    group.alpha = 0;
                    float start = burstDelay + b * stagger + .12f;
                    sequence.Insert(start, group.DOFade(1, .08f));
                    sequence.Insert(start, rect.DOScale(1, .12f).SetEase(Ease.OutQuad));
                    sequence.Insert(start, rect.DOAnchorPos(direction * radius * (j % 2 == 0 ? 1 : .72f), duration).SetEase(Ease.OutCubic));
                    sequence.Insert(start + .22f, group.DOFade(0, duration - .22f));
                    sequence.Insert(start + .25f, rect.DOScale(.25f, duration - .25f));
                }
            }
        }

        private void PlayPaperFountains()
        {
            if (paperEmitters == null) return;
            for (int e = 0; e < paperEmitters.Length; e++)
            {
                var emitter = paperEmitters[e];
                if (emitter == null) continue;
                float side = emitter.anchoredPosition.x < 0f ? 1f : -1f;
                for (int j = 0; j < emitter.childCount; j++)
                {
                    var paper = emitter.GetChild(j) as RectTransform;
                    if (paper == null) continue;
                    var group = paper.GetComponent<CanvasGroup>();
                    if (group == null) continue;
                    float spread = ((j * 17 + e * 11) % 47) / 46f;
                    float vx = side * Mathf.Lerp(paperSideSpeed.x, paperSideSpeed.y, spread);
                    float vy = Mathf.Lerp(paperUpSpeed.x, paperUpSpeed.y, ((j * 13) % 43) / 42f);
                    float spin = (j % 2 == 0 ? 1 : -1) * (240f + j % 7 * 50f);
                    float phase = j * 1.73f;
                    float start = .08f + j % 8 * .05f + e * .08f;
                    paper.anchoredPosition = Vector2.zero;
                    paper.localScale = Vector3.one;
                    group.alpha = 0f;
                    sequence.Insert(start, group.DOFade(1f, .06f));
                    sequence.Insert(start, DOVirtual.Float(0f, paperFlightSeconds, paperFlightSeconds, t =>
                    {
                        paper.anchoredPosition = new Vector2(vx * t + Mathf.Sin(t * 8f + phase) * t * 8f,
                            vy * t - .5f * paperGravity * t * t);
                        paper.localRotation = Quaternion.Euler(0f, 0f, phase * Mathf.Rad2Deg + spin * t);
                        paper.localScale = new Vector3(.22f + Mathf.Abs(Mathf.Cos(t * 8f + phase)) * .78f, 1f, 1f);
                    }).SetEase(Ease.Linear));
                    sequence.Insert(start + paperFlightSeconds - .45f, group.DOFade(0f, .45f));
                }
            }
        }

        public void Stop()
        {
            sequence?.Kill();
            sequence = null;
            if (paperEmitters != null)
                foreach (var emitter in paperEmitters)
                    if (emitter != null)
                        foreach (Transform paper in emitter)
                        {
                            var group = paper.GetComponent<CanvasGroup>();
                            if (group != null) group.alpha = 0f;
                        }
            if (bursts == null) return;
            foreach (var burst in bursts)
                if (burst != null)
                    foreach (Transform spark in burst)
                    {
                        var group = spark.GetComponent<CanvasGroup>();
                        if (group != null) group.alpha = 0;
                    }
        }
        private void OnDisable() => Stop();
        private void OnDestroy() => Stop();
    }
}
