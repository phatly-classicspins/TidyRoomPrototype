using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Game.Views
{
    /// <summary>One state of the event's bar; no <see cref="Reward"/> when all milestones are filled.</summary>
    public sealed class EventBarVisual
    {
        public int Color, Value, Need, Step;
        public Func<int, string> Count;
        public string[] Steps;
        public IReadOnlyList<RewardPart> Reward;
    }

    /// <summary>The event's win streak and the active milestone's bar, in the event popup and under the Level Complete card. After a win
    /// the items fly out of the lit multiplier, the bar fills, and a full one pays and gives way to the next milestone.</summary>
    public sealed class EventBarView : MonoBehaviour
    {
        private const int FlyCount = 10;
        private const float Left = -196f, BarWidth = 392f;   // the bar runs from the item's middle to the reward's
        private TextFace _face;
        private StreakStrip _streak;
        private RectTransform _rect, _item, _fill, _reward, _rewardParts;
        private UnityEngine.UI.Image _itemImage;
        private TextMeshProUGUI _count;
        private GameObject _check;

        /// <param name="barFirst">The bar above the streak (the popup), or under it (the win banner).</param>
        public static EventBarView Create(Transform parent, TextFace face, float x, float y, bool barFirst)
        {
            var root = LiveOpsKit.Node("EventBar", parent, x, y, 520f, 150f);
            var view = root.gameObject.AddComponent<EventBarView>();
            view._rect = root;
            view._face = face;
            float barY = barFirst ? 34f : 112f;
            view._streak = new StreakStrip(root, face, 0f, barFirst ? 116f : 30f, barFirst ? 480f : 420f, barFirst ? 62f : 52f);
            var bar = LiveOpsKit.Picture("Bar", root, BoosterArt.Ui("pill"), Color.white, 0f, barY, BarWidth + 20f, 56f);
            view._fill = LiveOpsKit.Picture("Fill", bar.transform, BoosterArt.Card, DesignTokens.EventColors[0], 0f, 0f, 60f, 38f).rectTransform;
            view._fill.anchorMin = view._fill.anchorMax = view._fill.pivot = new Vector2(0f, 0.5f);
            view._fill.anchoredPosition = new Vector2(7f, 3f);
            view._count = LiveOpsKit.Label(bar.transform, face, null, 30f, DesignTokens.OnColor, true, margin: new Vector4(40f, 0f, 40f, 6f));
            view._itemImage = LiveOpsKit.Picture("Item", root, BoosterArt.Gem, Color.white, Left - 14f, barY - 2f, 84f, 84f);
            view._item = view._itemImage.rectTransform;
            view._reward = LiveOpsKit.Node("Reward", root, -Left + 16f, barY - 2f, 90f, 90f);
            view._check = LiveOpsKit.Picture("Check", root, BoosterArt.Check, Color.white, -Left + 16f, barY - 4f, 70f, 70f).gameObject;
            view._check.SetActive(false);
            return view;
        }

        public void Set(EventBarVisual v)
        {
            _streak.Set(v.Steps, v.Step);
            _itemImage.color = _fill.GetComponent<UnityEngine.UI.Image>().color = DesignTokens.EventColors[v.Color];
            Value(v, v.Value);
            if (_rewardParts != null) Destroy(_rewardParts.gameObject);
            _rewardParts = v.Reward == null ? null : LiveOpsKit.RewardIcon(_reward, _face, v.Reward, 0f, 45f, 82f);
        }

        private void Value(EventBarVisual v, float value)
        {
            float share = v.Need <= 0 ? 1f : Mathf.Clamp01(value / v.Need);
            _fill.gameObject.SetActive(share > 0f);
            _fill.sizeDelta = new Vector2(Mathf.Max(40f, (BarWidth + 6f) * share), 38f);
            UiKit.SetText(_count, v.Count(Mathf.RoundToInt(value)));
        }

        /// <summary><paramref name="before"/> fills to <paramref name="to"/>; then <paramref name="after"/>.
        /// <paramref name="filled"/>: the milestone was filled and its reward pops.</summary>
        public IEnumerator Play(EventBarVisual before, int to, EventBarVisual after, float wait, Action filled)
        {
            Set(before);
            yield return new WaitForSecondsRealtime(wait);
            if (to > before.Value)
            {
                for (int i = 0; i < FlyCount; i++)
                    StartCoroutine(LiveOpsKit.Fly(_rect, BoosterArt.Gem, _itemImage.color, 52f, _streak.Lit, _item, i * 0.09f, 0.45f,
                        i % 3 == 0 ? () => StartCoroutine(LiveOpsKit.Punch(_item, 0.18f)) : (Action)null));
                yield return new WaitForSecondsRealtime(0.4f);
                yield return LiveOpsKit.Tween(0.95f, t => Value(before, Mathf.Lerp(before.Value, to, t)));
                yield return new WaitForSecondsRealtime(0.25f);
            }

            if (to >= before.Need)
            {
                _check.SetActive(true);
                filled?.Invoke();
                yield return LiveOpsKit.Punch(_check.transform, 0.4f);
                var parts = _rewardParts;
                yield return LiveOpsKit.Tween(0.55f, t =>   // the reward leaves the bar: it is the player's now
                {
                    if (parts == null) return;
                    parts.anchoredPosition = new Vector2(0f, -45f + 120f * LiveOpsKit.Smooth(t));
                    parts.localScale = Vector3.one * (t < 0.7f ? 1f + 0.5f * t : 1.35f * (1f - t) / 0.3f);
                });
                _check.SetActive(false);
            }

            Set(after);
            if (to >= before.Need) StartCoroutine(LiveOpsKit.Punch(_item, 0.25f));
        }
    }
}
