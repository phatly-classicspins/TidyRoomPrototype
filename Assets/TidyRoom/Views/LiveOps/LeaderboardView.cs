using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    public struct BoardRowVisual
    {
        public int Rank, Avatar, Points;
        public string Name, Status;
        public bool Online, IsPlayer;
        public IReadOnlyList<RewardPart> Reward;
    }

    /// <summary>
    /// The Leaderboard page (designer GDD 7.6): the countdown, the win streak, the podium of the first three and the rows under it, in
    /// one list. The Home footer's Ranking tab shows it over the footer; after a win it covers the screen, the points fly
    /// into the player's row and the row climbs to its new rank.
    /// </summary>
    public sealed class LeaderboardView : MonoBehaviour
    {
        private const float HeadHeight = 292f, RowHeight = 86f, ListWidth = 690f, ViewWidth = 720f, PodiumHeight = 372f, Foot = 24f;
        private const int FlyCount = 14;

        private sealed class Row
        {
            public RectTransform Rect, ScoreIcon;
            public TextMeshProUGUI Rank, Score;
        }

        private TextFace _face;
        private RectTransform _head;
        private TextMeshProUGUI _timer;
        private StreakStrip _streak;
        private ScrollRect _scroll;
        private RectTransform _content;
        private GameObject _bubble, _continue;
        private readonly List<Row> _rows = new List<Row>();
        private Func<int, string> _number;
        private Coroutine _run;
        private Action _finish;
        private CanvasGroup _group;

        public event Action InfoPressed, ContinuePressed;

        /// <param name="foot">Kept clear at the bottom: the Home footer, or the "Tap to continue" line.</param>
        /// <param name="number">Points and ranks as text.</param>
        public static LeaderboardView Create(Transform parent, TextFace face, string title, string info, float foot, Func<int, string> number)
        {
            var root = LiveOpsKit.Stretch("LeaderboardView", parent);
            var view = root.gameObject.AddComponent<LeaderboardView>();
            view._face = face;
            view._number = number;
            view._group = root.gameObject.AddComponent<CanvasGroup>();
            root.gameObject.AddComponent<RectMask2D>();
            var back = root.gameObject.AddComponent<Image>();
            back.color = DesignTokens.TrackBack;
            UiKit.Button(back, view.Tapped);
            LiveOpsKit.Cover(root, BoosterArt.Ui("ground"));
            var safe = LiveOpsKit.Stretch("Safe", root);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            view._head = safe;
            var ribbon = LiveOpsKit.Picture("Title", safe, BoosterArt.Ui("ribbon"), Color.white, 0f, 66f, 460f, 108f);
            LiveOpsKit.Label(ribbon.transform, face, title, 50f, DesignTokens.OnColor, true, margin: new Vector4(34f, 4f, 34f, 18f));
            LiveOpsKit.Info(safe, face, info, -300f, 158f, () => view.InfoPressed?.Invoke());
            view._timer = LiveOpsKit.Timer(safe, face, 14f, 158f);
            view._streak = new StreakStrip(safe, face, 0f, 234f, 500f, 66f);
            (view._scroll, view._content) = LiveOpsKit.List(safe, 0f, 0f, ViewWidth, 0f, 0f);
            var list = view._scroll.viewport;
            list.anchorMin = new Vector2(0.5f, 0f);
            list.offsetMin = new Vector2(-ViewWidth / 2f, foot);
            list.offsetMax = new Vector2(ViewWidth / 2f, -HeadHeight + 16f);
            return view;
        }

        public void SetTimer(string text) => UiKit.SetText(_timer, text);
        public void SetStreak(string[] steps, int lit) => _streak.Set(steps, lit);

        /// <summary>Fade in or out (the footer's page change).</summary>
        public void Fade(bool shown, Action done)
        {
            _group.alpha = shown ? 0f : 1f;
            StartCoroutine(Run());
            IEnumerator Run()
            {
                yield return LiveOpsKit.Tween(DesignTokens.Motion.TabFade, t => _group.alpha = shown ? t : 1f - t);
                done?.Invoke();
            }
        }

        // ── the list ───────────────────────────────────────────────────────────────

        private static float RowY(int rank) => PodiumHeight + (rank - 3.5f) * RowHeight;
        private static float PlaceY(int rank) => rank <= 3 ? PodiumHeight / 2f : RowY(rank);

        /// <summary>All the rows, best first, with the player's in view.</summary>
        public void SetRows(IReadOnlyList<BoardRowVisual> rows)
        {
            _bubble = null;
            LiveOpsKit.Clear(_content);
            _rows.Clear();
            _content.sizeDelta = new Vector2(ViewWidth, PodiumHeight + Mathf.Max(0, rows.Count - 3) * RowHeight + Foot);
            LiveOpsKit.Picture("Rays", _content, BoosterArt.Ui("rays"), new Color(1f, 1f, 1f, 0.8f), 0f, 130f, 420f, 420f);
            foreach (var r in rows) _rows.Add(r.Rank <= 3 ? Podium(r) : Line(r));
            var me = rows.FirstOrDefault(r => r.IsPlayer);
            LiveOpsKit.ScrollTo(_scroll, PlaceY(me.Rank));
        }

        private Row Podium(BoardRowVisual r)
        {
            float x = r.Rank == 1 ? 0f : r.Rank == 2 ? -228f : 228f, w = r.Rank == 1 ? 226f : 208f, h = r.Rank == 1 ? 256f : r.Rank == 2 ? 228f : 214f;
            var node = LiveOpsKit.Node("Podium", _content, x, PodiumHeight - 10f - h / 2f, w, h);
            var row = new Row { Rect = node };
            Avatar(node, r, 0f, -30f, 92f);
            LiveOpsKit.Picture("Column", node, BoosterArt.Ui(r.Rank == 1 ? "yellow" : r.Rank == 2 ? "blue" : "ribbon"), Color.white, 0f, h / 2f, w, h);
            LiveOpsKit.Picture("Badge", node, BoosterArt.Dot, DesignTokens.OnColor, 0f, 22f, 62f, 62f);
            var badge = LiveOpsKit.Picture("Badge", node, BoosterArt.Dot, DesignTokens.EventColors[r.Rank == 1 ? 1 : r.Rank == 2 ? 2 : 3], 0f, 22f, 52f, 52f);
            row.Rank = LiveOpsKit.Label(badge.transform, _face, _number(r.Rank), 32f, DesignTokens.OnColor, true);
            LiveOpsKit.Label("Name", node, _face, r.Name, 28f, DesignTokens.OnColor, true, 0f, 68f, w - 34f, 32f);
            var gift = LiveOpsKit.Picture("Gift", node, BoosterArt.Ui("gift"), Color.white, 0f, h - 97f, r.Rank == 1 ? 78f : 62f, r.Rank == 1 ? 80f : 63f);
            UiKit.Button(gift, () => ShowReward(r, node, h - 97f));
            var pill = LiveOpsKit.Picture("Score", node, BoosterArt.Card, DesignTokens.OnColor, 12f, h - 42f, 130f, 38f);
            row.Score = LiveOpsKit.Label(pill.transform, _face, _number(r.Points), 28f, DesignTokens.Ink, false, margin: new Vector4(24f, 0f, 8f, 0f));
            row.ScoreIcon = LiveOpsKit.Picture("Star", node, BoosterArt.Ui("star"), Color.white, -56f, h - 44f, 52f, 50f).rectTransform;
            return row;
        }

        private Row Line(BoardRowVisual r)
        {
            const float h = RowHeight - 8f, mid = h * 0.47f;
            var node = LiveOpsKit.Node("Row", _content, 0f, RowY(r.Rank), ListWidth - 20f, h);
            var row = new Row { Rect = node };
            LiveOpsKit.Picture("Plate", node, BoosterArt.Ui(r.IsPlayer ? "yellow" : "plate"), Color.white, 0f, h / 2f, r.IsPlayer ? ListWidth - 6f : ListWidth - 30f, r.IsPlayer ? h + 4f : h);
            row.Rank = LiveOpsKit.Label("Rank", node, _face, _number(r.Rank), 34f, DesignTokens.Ink, false, -276f, mid, 64f, 48f);
            Avatar(node, r, -208f, mid, 58f);
            LiveOpsKit.Label("Name", node, _face, r.Name, 28f, DesignTokens.Ink, false, -76f, mid - 13f, 184f, 34f, TextAlignmentOptions.Left);
            var status = LiveOpsKit.Picture("Status", node, BoosterArt.Card, r.Online ? DesignTokens.Online : DesignTokens.Offline, -130f, mid + 18f, 76f, 24f);
            LiveOpsKit.Label(status.transform, _face, r.Status, 17f, DesignTokens.OnColor, false, margin: new Vector4(6f, 0f, 6f, 0f));
            var pill = LiveOpsKit.Picture("Score", node, BoosterArt.Card, DesignTokens.OnColor, 142f, mid, 140f, 42f);
            row.Score = LiveOpsKit.Label(pill.transform, _face, _number(r.Points), 30f, DesignTokens.Ink, false, margin: new Vector4(26f, 0f, 10f, 0f));
            row.ScoreIcon = LiveOpsKit.Picture("Star", node, BoosterArt.Ui("star"), Color.white, 70f, mid, 54f, 52f).rectTransform;
            var gift = LiveOpsKit.Picture("Gift", node, BoosterArt.Ui("gift"), Color.white, 268f, mid - 2f, 66f, 68f);
            UiKit.Button(gift, () => ShowReward(r, node, mid));
            return row;
        }

        private void Avatar(Transform parent, BoardRowVisual r, float x, float y, float size)
        {
            LiveOpsKit.Picture("Frame", parent, BoosterArt.Card, DesignTokens.OnColor, x, y, size + 8f, size + 8f);
            var plate = LiveOpsKit.Picture("Avatar", parent, BoosterArt.Card, DesignTokens.Avatars[r.Avatar % DesignTokens.Avatars.Length], x, y, size, size);
            LiveOpsKit.Picture("Bunny", plate.transform, BoosterArt.Avatar, Color.white, 0f, size / 2f, size * 0.95f, size * 0.95f);
        }

        // a gift was tapped: what that rank pays, beside it; the same gift again closes it
        private void ShowReward(BoardRowVisual r, RectTransform node, float y)
        {
            if (_run != null) return;
            bool same = _bubble != null && _bubble.transform.parent == node;
            if (_bubble != null) Destroy(_bubble);
            _bubble = null;
            if (same) return;
            node.SetAsLastSibling();
            float w = r.Reward.Count > 1 ? 470f : 190f, x = r.Rank <= 3 ? -node.anchoredPosition.x * (w > 300f ? 0.55f : 0f) : 226f - w / 2f;
            _bubble = LiveOpsKit.Bubble(node, _face, r.Reward, x, y, w);
        }

        // ── after a win ────────────────────────────────────────────────────────────

        /// <summary>From <paramref name="before"/> to <paramref name="after"/>, then <paramref name="hint"/> ("Tap to continue"). A tap
        /// on the way skips to the end; one at the end raises <see cref="ContinuePressed"/>.</summary>
        public void PlayWin(IReadOnlyList<BoardRowVisual> before, IReadOnlyList<BoardRowVisual> after, string hint)
        {
            SetRows(before);
            _scroll.enabled = false;
            _finish = () =>
            {
                if (_run != null) StopAllCoroutines();
                _run = null;
                _finish = null;
                foreach (Transform child in _head) if (child.name == "Fly") Destroy(child.gameObject);
                SetRows(after);
                _scroll.enabled = true;
                var line = LiveOpsKit.Label("Continue", _head, _face, hint, 44f, DesignTokens.OnColor, true, 0f, 0f, 500f, 60f);
                var place = (RectTransform)line.transform.parent;
                place.anchorMin = place.anchorMax = new Vector2(0.5f, 0f);
                place.anchoredPosition = new Vector2(0f, 66f);
                _continue = place.gameObject;
                var me = after.First(r => r.IsPlayer);
                if (me.Rank < before.First(r => r.IsPlayer).Rank) StartCoroutine(LiveOpsKit.Punch(_rows[me.Rank - 1].Rect, 0.1f));
            };
            _run = StartCoroutine(Win(before, after));
        }

        private void Tapped()
        {
            if (_finish != null) _finish();
            else if (_continue != null) ContinuePressed?.Invoke();
        }

        private IEnumerator Win(IReadOnlyList<BoardRowVisual> before, IReadOnlyList<BoardRowVisual> after)
        {
            BoardRowVisual old = before.First(r => r.IsPlayer), now = after.First(r => r.IsPlayer);
            var row = _rows[old.Rank - 1];
            yield return new WaitForSecondsRealtime(0.8f);
            for (int i = 0; i < FlyCount; i++)
                StartCoroutine(LiveOpsKit.Fly(_head, BoosterArt.Ui("star"), Color.white, 48f, _streak.Lit, row.ScoreIcon, i * 0.1f, 0.6f, null));
            yield return new WaitForSecondsRealtime(0.55f);
            yield return LiveOpsKit.Tween(FlyCount * 0.1f, t =>
            {
                UiKit.SetText(row.Score, _number(Mathf.RoundToInt(Mathf.Lerp(old.Points, now.Points, t))));
                row.ScoreIcon.localScale = Vector3.one * (1f + 0.12f * Mathf.Abs(Mathf.Sin(t * FlyCount * Mathf.PI)));
            });
            yield return new WaitForSecondsRealtime(0.25f);

            int to = Mathf.Max(4, now.Rank);   // the podium is reached by the last step, from the first row under it
            if (to < old.Rank) yield return Climb(row, old.Rank, to);
            else if (now.Rank < old.Rank) yield return LiveOpsKit.Punch(row.Rect, 0.08f);
            _finish?.Invoke();
        }

        // the row lifts, passes the rows above it (each steps down one place), and settles
        private IEnumerator Climb(Row row, int from, int to)
        {
            row.Rect.SetAsLastSibling();
            yield return LiveOpsKit.Tween(0.15f, t => row.Rect.localScale = Vector3.one * (1f + 0.04f * t));
            yield return LiveOpsKit.Tween(Mathf.Clamp(0.3f + 0.12f * (from - to), 0.45f, 1.4f), t =>
            {
                float at = Mathf.Lerp(from, to, LiveOpsKit.Smooth(t));
                float y = PodiumHeight + (at - 3.5f) * RowHeight;
                row.Rect.anchoredPosition = new Vector2(0f, -y);
                LiveOpsKit.ScrollTo(_scroll, y);
                UiKit.SetText(row.Rank, _number(Mathf.RoundToInt(at)));
                for (int rank = to; rank < from; rank++)
                {
                    float down = Mathf.Clamp01(rank + 1f - at);   // it starts to step down when the climber reaches it
                    var other = _rows[rank - 1];
                    other.Rect.anchoredPosition = new Vector2(0f, -(RowY(rank) + RowHeight * down));
                    UiKit.SetText(other.Rank, _number(rank + (down > 0.5f ? 1 : 0)));
                }
            });
            yield return LiveOpsKit.Tween(0.12f, t => row.Rect.localScale = Vector3.one * (1.04f - 0.04f * t));
        }
    }
}
