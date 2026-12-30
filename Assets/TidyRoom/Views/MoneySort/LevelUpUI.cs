using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    public sealed class FeatureMilestoneProgress
    {
        public readonly int Current;
        public readonly int Total;
        public readonly Sprite Icon;
        public readonly string FallbackLabel;

        public FeatureMilestoneProgress(int current, int total, Sprite icon, string fallbackLabel)
        {
            Current = Mathf.Max(0, current);
            Total = Mathf.Max(1, total);
            Icon = icon;
            FallbackLabel = fallbackLabel ?? string.Empty;
        }

        public static FeatureMilestoneProgress FromUnlockLevels(
            int previousUnlockLevel,
            int nextUnlockLevel,
            int nextLevel,
            Sprite icon,
            string fallbackLabel)
        {
            var total = Mathf.Max(1, nextUnlockLevel - previousUnlockLevel );
            var current = Mathf.Clamp(nextLevel - previousUnlockLevel, 0, total);
            return new FeatureMilestoneProgress(current, total, icon, fallbackLabel);
        }
    }

    public sealed class LevelUpRewardOffer
    {
        public readonly int BaseCoins;
        // Bonus wheel segments, left to right. The ad multiplies the base reward by the picked one.
        public readonly int[] Multipliers;
        // Called with the picked multiplier; reports whether the ad paid out.
        public readonly Action<int, Action<bool>> RequestBonus;
        // A level skipped with an ad completes without any coin reward.
        public readonly bool Skipped;

        public LevelUpRewardOffer(
            int baseCoins,
            int[] multipliers,
            Action<int, Action<bool>> requestBonus,
            bool skipped = false)
        {
            BaseCoins = Mathf.Max(0, baseCoins);
            Multipliers = multipliers;
            RequestBonus = requestBonus;
            Skipped = skipped;
        }

        // What the ad adds on top of the already granted base: x3 on 40 => +80.
        public int GetBonusCoins(int multiplier) => BaseCoins * Mathf.Max(0, multiplier - 1);
    }

    public sealed class LevelUpUI : UIBase
    {
        [Header("Session win streak")]
        [SerializeField] private Image _celebrationArtwork;
        [SerializeField] private Sprite[] _celebrationHeadings = Array.Empty<Sprite>();
        public void SetWinCelebration(int tier)
        {
            if (_celebrationArtwork == null || _celebrationHeadings.Length == 0) return;
            var sprite = _celebrationHeadings[Mathf.Clamp(tier, 0, _celebrationHeadings.Length - 1)];
            if (sprite != null) _celebrationArtwork.sprite = sprite;
        }

        private bool _initializedForCardSlot;
        private bool _externalBonus;
        private bool _externalBonusEnabled;
        public override void Init(object manager){if(_initializedForCardSlot)return;_initializedForCardSlot=true;base.Init(manager);_rewardedCoinButton?.onClick.AddListener(RequestBonusReward);_continueButton?.onClick.AddListener(OnContinueClicked);_closeButton?.onClick.AddListener(OnContinueClicked);}
        public void SetExternalBonus(string[] segments,string amount,bool available,Action pressed){_externalBonus=true;_externalBonusEnabled=available;if(_bonusWheel!=null){_bonusWheel.StopSwing();_bonusWheel.gameObject.SetActive(false);}OverrideButton("_rewardedCoinButton",pressed,available);SetAd("_rewardedCoinButton",available);if(_showBonusAmount && _rewardedCoinText!=null && amount!=null)_rewardedCoinText.text=amount;}
        public void SetExternalNeedle(float angle,string amount)
        {
            _bonusWheel?.SetExternalAngle(angle);
            if (!_showBonusAmount || _rewardedCoinText == null || amount == null || _rewardedCoinText.text == amount) return;
            _rewardedCoinText.text = amount;
            // the amount pops each time it changes, so the number reads as jumping with the needle (Blockery)
            _bonusAmountPunch?.Kill(true);
            _rewardedCoinText.transform.localScale = Vector3.one;
            _bonusAmountPunch = _rewardedCoinText.transform.DOPunchScale(Vector3.one * 0.25f, 0.18f, 1, 0f).SetUpdate(true);
        }
        private Tween _bonusAmountPunch;

        /// <summary>The Next label's font, for what is built in code.</summary>
        public Game.Views.TextFace Face => new Game.Views.TextFace(_continueButton.GetComponentInChildren<TMP_Text>(true));

        // Money Sort's level complete coin fly (CoinRewardFlyAnimation): coins burst out of the pressed button and stream into
        // the wallet in the corner. onCoinLanded gets (landed, flying); onFinished always runs once, also when killed early.
        public void PlayCoinFly(bool fromBonus, int amount, Action<int, int> onCoinLanded, Action onFinished)
        {
            var source = (fromBonus ? _rewardedCoinButton : _continueButton)?.transform as RectTransform;
            _coinFly?.Kill(true);
            _coinFly = CoinRewardFlyAnimation.Play(_coinFlySprite, source, transform, WalletCoinIcon(), amount, onCoinLanded, onFinished);
        }
        private Sequence _coinFly;
        private RectTransform _walletCoinIcon;
        public void SetCoinFlyTarget(RectTransform target) => _walletCoinIcon = target;
        private RectTransform WalletCoinIcon()
        {
            if (_walletCoinIcon != null) return _walletCoinIcon;
            foreach (var t in GetComponentsInChildren<RectTransform>(true))
                if (t.name == "CoinIcon" && t.parent != null && t.parent.name == "Wallet") return _walletCoinIcon = t;
            return null;
        }
        public void SetExternalBonusEnabled(bool enabled){_externalBonusEnabled=enabled;SetAd("_rewardedCoinButton",enabled);}
        // a press in flight (needle stopped, ad about to play): the button only stops taking taps, it never reads "No ads
        // available" â€” that look is SetExternalBonusEnabled's, for an ad that is not loaded (as Money Sort's request in flight)
        public void SetExternalBonusInteractable(bool interactable)=>SetRewardedCoinButtonInteractable(interactable);

        [SerializeField] private TextMeshProUGUI _levelText;
        [Header("Coin reward")]
        [SerializeField] private TextMeshProUGUI _coinRewardText;
        [Tooltip("Coin icon that flies into the coin bar when the player leaves the screen.")]
        [SerializeField] private Sprite _coinFlySprite;
        [SerializeField] private Button _rewardedCoinButton;
        [SerializeField] private TextMeshProUGUI _rewardedCoinText;
        [SerializeField] private bool _showBonusAmount = true;
        [Tooltip("Coin reward visuals hidden when the level was skipped with an ad.")]
        [SerializeField] private GameObject[] _coinRewardObjects;
        [SerializeField] private BonusMultiplierWheelUI _bonusWheel;
        [Tooltip("Pause between stopping the wheel and playing the rewarded ad.")]
        [SerializeField, Min(0f)] private float _bonusAdDelay = 1f;
        [SerializeField] private Button _continueButton;
        [SerializeField] private Button _closeButton;
        [SerializeField] private Sprite _hardContinueSprite;
        [SerializeField] private bool _preserveAuthoredContinueSize;
        [SerializeField] private GameObject _hardContinueLabel;
        [SerializeField] private ExcellentFireworksView _excellentFireworks;

        public void SetHardContinue(bool hard)
        {
            if (_continueButton.targetGraphic is Image image)
            {
                image.overrideSprite = hard ? _hardContinueSprite : null;
                var sprite = image.overrideSprite != null ? image.overrideSprite : image.sprite;
                if (sprite != null && !_preserveAuthoredContinueSize)
                    image.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                        image.rectTransform.rect.width * sprite.rect.height / sprite.rect.width);
            }
            if (_hardContinueLabel != null) _hardContinueLabel.SetActive(hard);
        }
        [Header("Next feature progress")]
        [SerializeField] private GameObject _featureProgressRoot;
        [SerializeField] private Image _featureProgressFill;
        [SerializeField] private TextMeshProUGUI _featureProgressText;
        [SerializeField] private Image _featureIcon;
        [SerializeField] private TextMeshProUGUI _featureFallbackText;
        [Tooltip("Wait for the popup to appear before the bar moves from the previous count.")]
        [SerializeField, Min(0f)] private float _featureProgressDelay = 0.5f;
        [SerializeField, Min(0.05f)] private float _featureProgressFillDuration = 1.2f;
        [Header("Unlocked chip reward")]
        // [SerializeField] private GameObject _unlockRewardRoot;
        [SerializeField] private RectTransform _rotatingGlow;
        [SerializeField] private RectTransform _secondaryRotatingGlow;
        // [SerializeField] private RawImage _chipPreviewImage;
        // [SerializeField] private Camera _chipPreviewCamera;
        // [SerializeField] private Transform _unlockChipPivot;
        // [SerializeField] private ChipView _unlockChipView;
        [SerializeField, Min(0.1f)] private float _glowRotationDuration = 5f;
        [SerializeField, Min(0.05f)] private float _chipPopDuration = 0.35f;
        [SerializeField, Range(0f, 0.5f)] private float _chipPulseStrength = 0.12f;
        [SerializeField, Min(0.1f)] private float _chipRotationDuration = 2.5f;
        [Header("ComfirmIndicator")]
        [SerializeField] private TextMeshProUGUI _confirmIndicator;
        [SerializeField, Min(0.05f)] private float _fadeDuration = 0.65f;
        [SerializeField, Range(0f, 1f)] private float _minimumFadeAlpha = 0.18f;

        private Action _tapAction;
        private LevelUpRewardOffer _rewardOffer;
        private Tween _bonusAdDelayTween;
        private Tween _featureProgressTween;
        private Sequence _rewardSequence;
        private Vector3 _chipBaseScale = Vector3.one;
        private bool _bonusRequestInFlight;
        private bool _bonusRewardClaimed;

        public Sprite CoinFlySprite => _coinFlySprite;
        // The button the player pressed to leave: the coins fly out of it.
        public RectTransform CoinFlySource { get; private set; }

        private void Awake() => Init(null);

        private void OnContinueClicked()
        {
            if (_bonusRequestInFlight)
                return;
            CoinFlySource = _continueButton.transform as RectTransform;
            Continue();
        }

        public override void SetData(params object[] data)
        {
            if (data.Length > 0)
            {
                _levelText.text = data[0] switch
                {
                    int level => $"{level}",
                    string title => title,
                    _ => _levelText.text
                };
            }

            var unlockedChipLevel = data.Length > 1 && data[1] is int value
                ? value
                : -1;
            var chipMaterial = data.Length > 2 ? data[2] as Material : null;
            _tapAction = data.Length > 3 ? data[3] as Action : null;
            SetFeatureProgress(data.Length > 4 ? data[4] as FeatureMilestoneProgress : null);
            SetCoinReward(data.Length > 5 ? data[5] as LevelUpRewardOffer : null);
            SetUnlockReward(unlockedChipLevel, chipMaterial);
        }

        private void SetCoinReward(LevelUpRewardOffer offer)
        {
            _bonusRequestInFlight = false;
            _bonusRewardClaimed = false;
            CoinFlySource = null;
            KillBonusAdDelay();
            _bonusAmountPunch?.Kill(true);
            _rewardOffer = offer;
            var canRequestBonus = offer?.RequestBonus != null;

            var skipped = offer?.Skipped == true;
            if (_coinRewardObjects != null)
            {
                foreach (var coinRewardObject in _coinRewardObjects)
                {
                    if (coinRewardObject != null)
                        coinRewardObject.SetActive(!skipped);
                }
            }
            if (_coinRewardText != null)
                _coinRewardText.text = (offer?.BaseCoins ?? 0).ToString();
            if (_rewardedCoinButton != null)
            {
                _rewardedCoinButton.gameObject.SetActive(canRequestBonus);
                RewardedAdButton.Bind(
                    _rewardedCoinButton,
                    canRequestBonus ? AdsPlacement.LevelCompleteReward : null,
                    canRequestBonus);
            }
            if (_bonusWheel != null)
            {
                _bonusWheel.StopSwing();
                _bonusWheel.gameObject.SetActive(false);
            }
            RefreshBonusText();
        }

        private void RefreshBonusText()
        {
            if (!_showBonusAmount || _rewardedCoinText == null || _rewardOffer == null)
                return;
            const int multiplier = 2;
            _rewardedCoinText.text = $"+{_rewardOffer.GetBonusCoins(multiplier)}";
        }

        private void KillBonusAdDelay()
        {
            _bonusAdDelayTween?.Kill();
            _bonusAdDelayTween = null;
        }

        private void SetFeatureProgress(FeatureMilestoneProgress progress)
        {
            _featureProgress = progress;
            KillFeatureProgress();
            if (_featureProgressRoot == null)
                return;

            var visible = progress != null;
            _featureProgressRoot.SetActive(visible);
            if (!visible)
                return;

            // The bar starts from the count before this win (0->1, 1->2) and fills up to it.
            var total = progress.Total;
            var current = Mathf.Clamp(progress.Current, 0, total);
            var previous = Mathf.Max(0, current - 1);
            if (current == previous)
            {
                SetFeatureProgressDisplay(current / (float)total, current, total);
            }
            else
            {
                SetFeatureProgressDisplay(previous / (float)total, previous, total);
                _featureProgressTween = DOVirtual.Float(
                        previous / (float)total,
                        current / (float)total,
                        _featureProgressFillDuration,
                        fill =>
                        {
                            SetFeatureFill(fill);
                        })
                    .SetDelay(_featureProgressDelay)
                    .SetEase(Ease.InOutSine)
                    .SetUpdate(true)
                    .OnComplete(() =>
                    {
                        _featureProgressTween = null;
                        SetFeatureProgressDisplay(current / (float)total, current, total);
                    });
            }

            var hasIcon = progress.Icon != null;
            if (_featureIcon != null)
            {
                _featureIcon.gameObject.SetActive(hasIcon);
                _featureIcon.sprite = progress.Icon;
            }
            if (_featureFallbackText != null)
            {
                _featureFallbackText.gameObject.SetActive(!hasIcon);
                _featureFallbackText.text = progress.FallbackLabel;
            }
        }

        private void SetFeatureProgressDisplay(float fill, int count, int total)
        {
            SetFeatureFill(fill);
            if (_featureProgressText != null)
                _featureProgressText.text = $"{count}/{total}";
        }

        private void SetFeatureFill(float fill)
        {
            if (_featureProgressFill == null) return;
            var amount = Mathf.Clamp01(fill);
            _featureProgressFill.enabled = amount > 0f;
            _featureProgressFill.fillAmount = amount;
        }

        private void KillFeatureProgress()
        {
            _featureProgressTween?.Kill();
            _featureProgressTween = null;
        }

        public override void Show()
        {
            CacheWinPose();
            RestoreHeldWinParts();
            ResetWinMotion();
            base.Show();
            PlayRewardAnimation();
            StopConfirmAnimation();
        }

        // The "Excellent!" beat: only the heading and its confetti draw; the reward panel waits until SetCelebrating(false)
        // brings back exactly what was showing, and the heading then gives way to the panel.
        private FeatureMilestoneProgress _featureProgress;
        private bool _celebrating;
        private static readonly string[] CelebrationParts = { "ExcellentFireworks", "ExcellentTextImage" };
        private readonly System.Collections.Generic.List<GameObject> _heldForCelebration = new System.Collections.Generic.List<GameObject>();

        /// <summary>How long the confetti of the "Excellent!" beat runs.</summary>
        public float CelebrationSeconds => _excellentFireworks != null ? _excellentFireworks.Duration : 0f;

        public void SetCelebrating(bool on)
        {
            var content = transform.Find("Content");
            if (content == null) return;
            if (on == _celebrating) return;
            _celebrating = on;
            if (on)
            {
                KillFeatureProgress();
                _heldForCelebration.Clear();
                // The banner anchors to the popup root, outside the centered reward content.
                if (_featureProgressRoot != null && _featureProgressRoot.activeSelf)
                {
                    _heldForCelebration.Add(_featureProgressRoot);
                    _featureProgressRoot.SetActive(false);
                }
                foreach (Transform child in content)
                {
                    if (Array.IndexOf(CelebrationParts, child.name) >= 0) { child.gameObject.SetActive(true); continue; }
                    if (!child.gameObject.activeSelf) continue;
                    _heldForCelebration.Add(child.gameObject);
                    child.gameObject.SetActive(false);
                }
                _excellentFireworks?.Play();
                PlayHeadingEntrance();
                return;
            }

            foreach (var part in _heldForCelebration)
                if (part != null) part.SetActive(true);
            _heldForCelebration.Clear();
            foreach (var name in CelebrationParts)
            {
                var part = content.Find(name);
                if (part != null) part.gameObject.SetActive(false);
            }
            _headingMotion?.Kill();
            SetFeatureProgress(_featureProgress);
            PlayRewardAnimation();
            PlayRewardEntrance();
        }

        [Header("Win motion â€” authored popup parts")]
        [SerializeField] private RectTransform _winHeading;
        [SerializeField] private CanvasGroup _winHeadingGroup;
        [SerializeField] private RectTransform _rewardCard;
        [SerializeField] private CanvasGroup _rewardCardGroup;
        [SerializeField] private RectTransform _rewardCoins;
        [SerializeField] private CanvasGroup _featureBannerGroup;
        [SerializeField] private RectTransform[] _rewardGlints = Array.Empty<RectTransform>();
        private Sequence _headingMotion, _panelMotion, _glintMotion;
        private bool _winPoseCached;
        private Vector3 _headingScale, _cardScale, _coinsScale;
        private Vector2 _bannerPosition;

        private void CacheWinPose()
        {
            if (_winPoseCached) return;
            _winPoseCached = true;
            if (_winHeading != null) _headingScale = _winHeading.localScale;
            if (_rewardCard != null) _cardScale = _rewardCard.localScale;
            if (_rewardCoins != null) _coinsScale = _rewardCoins.localScale;
            if (_featureProgressRoot != null) _bannerPosition = ((RectTransform)_featureProgressRoot.transform).anchoredPosition;
        }

        private void RestoreHeldWinParts()
        {
            foreach (var part in _heldForCelebration)
                if (part != null) part.SetActive(true);
            _heldForCelebration.Clear();
            _celebrating = false;
        }

        private void StopWinTweens()
        {
            _headingMotion?.Kill(); _headingMotion = null;
            _panelMotion?.Kill(); _panelMotion = null;
            _glintMotion?.Kill(); _glintMotion = null;
            if (_rewardGlints != null)
                foreach (var glint in _rewardGlints)
                    if (glint != null && glint.TryGetComponent<CanvasGroup>(out var group)) group.alpha = 0f;
        }

        private void ResetWinMotion()
        {
            StopWinTweens();
            if (!_winPoseCached) return;
            if (_winHeading != null) _winHeading.localScale = _headingScale;
            if (_winHeadingGroup != null) _winHeadingGroup.alpha = 1f;
            if (_rewardCard != null) _rewardCard.localScale = _cardScale;
            if (_rewardCardGroup != null) { _rewardCardGroup.alpha = 1f; _rewardCardGroup.blocksRaycasts = true; }
            if (_rewardCoins != null) _rewardCoins.localScale = _coinsScale;
            if (_featureProgressRoot != null) ((RectTransform)_featureProgressRoot.transform).anchoredPosition = _bannerPosition;
            if (_featureBannerGroup != null) _featureBannerGroup.alpha = 1f;
        }

        private void PlayHeadingEntrance()
        {
            CacheWinPose();
            StopWinTweens();
            if (_winHeading == null) return;
            _winHeading.localScale = _headingScale * .18f;
            if (_winHeadingGroup != null) _winHeadingGroup.alpha = 0f;
            float exitAt = Mathf.Max(MotionTokens.WinHeadingPop, CelebrationSeconds - MotionTokens.WinHeadingExit);
            _headingMotion = DOTween.Sequence().SetUpdate(true)
                .Append(_winHeading.DOScale(_headingScale, MotionTokens.WinHeadingPop).SetEase(Ease.OutBack))
                .Append(_winHeading.DOScale(Vector3.Scale(_headingScale, new Vector3(1.035f, .965f, 1f)), .10f).SetEase(Ease.InOutSine))
                .Append(_winHeading.DOScale(_headingScale, .14f).SetEase(Ease.OutSine))
                .Insert(exitAt, _winHeading.DOScale(_headingScale * .82f, MotionTokens.WinHeadingExit).SetEase(Ease.InBack));
            if (_winHeadingGroup != null)
            {
                _headingMotion.Insert(0f, _winHeadingGroup.DOFade(1f, .12f));
                _headingMotion.Insert(exitAt, _winHeadingGroup.DOFade(0f, MotionTokens.WinHeadingExit));
            }
        }

        private void PlayRewardEntrance()
        {
            CacheWinPose();
            _panelMotion?.Kill();
            _panelMotion = DOTween.Sequence().SetUpdate(true);
            if (_rewardCard != null)
            {
                _rewardCard.localScale = _cardScale * .82f;
                _panelMotion.Insert(0f, _rewardCard.DOScale(_cardScale, MotionTokens.WinPopupPop).SetEase(Ease.OutBack));
            }
            if (_rewardCardGroup != null)
            {
                _rewardCardGroup.alpha = 0f;
                _rewardCardGroup.blocksRaycasts = false;
                _panelMotion.Insert(0f, _rewardCardGroup.DOFade(1f, .16f));
            }
            if (_rewardCoins != null)
            {
                _rewardCoins.localScale = _coinsScale * .72f;
                _panelMotion.Insert(.12f, _rewardCoins.DOScale(_coinsScale, MotionTokens.WinRewardPop).SetEase(Ease.OutBack));
            }
            if (_featureProgressRoot != null && _featureProgressRoot.activeSelf)
            {
                var rect = (RectTransform)_featureProgressRoot.transform;
                rect.anchoredPosition = _bannerPosition - Vector2.up * MotionTokens.WinBannerLift;
                _panelMotion.Insert(.12f, rect.DOAnchorPos(_bannerPosition, MotionTokens.WinBannerSlide).SetEase(Ease.OutCubic));
                if (_featureBannerGroup != null)
                {
                    _featureBannerGroup.alpha = 0f;
                    _panelMotion.Insert(.12f, _featureBannerGroup.DOFade(1f, MotionTokens.WinBannerSlide));
                }
            }
            _panelMotion.OnComplete(() => { if (_rewardCardGroup != null) _rewardCardGroup.blocksRaycasts = true; });
            PlayRewardGlints();
        }

        private void PlayRewardGlints()
        {
            _glintMotion?.Kill();
            if (_rewardGlints == null || _rewardGlints.Length == 0) return;
            _glintMotion = DOTween.Sequence().SetUpdate(true);
            for (int i = 0; i < _rewardGlints.Length; i++)
            {
                var glint = _rewardGlints[i];
                if (glint == null || !glint.TryGetComponent<CanvasGroup>(out var group)) continue;
                float start = .25f + i * .12f;
                group.alpha = 0f;
                glint.localScale = Vector3.zero;
                _glintMotion.Insert(start, group.DOFade(1f, .15f));
                _glintMotion.Insert(start, glint.DOScale(1f, .22f).SetEase(Ease.OutQuad));
                _glintMotion.Insert(start + .22f, group.DOFade(0f, .28f));
                _glintMotion.Insert(start + .22f, glint.DOScale(0f, .28f));
            }
            _glintMotion.AppendInterval(.45f).SetLoops(-1, LoopType.Restart);
        }

        public override void Hide()
        {
            StopWinTweens();
            _excellentFireworks?.Stop();
            StopConfirmAnimation();
            StopRewardAnimation();
            KillBonusAdDelay();
            KillFeatureProgress();
            _tapAction = null;
            _rewardOffer = null;
            base.Hide();
        }

        private void Continue()
        {
            if (_bonusRequestInFlight)
                return;

            var action = _tapAction;
            _tapAction = null;
            action?.Invoke();
        }

        private void RequestBonusReward()
        {
            var request = _rewardOffer?.RequestBonus;
            // No tap action left: the player already continued and the coins are flying.
            if (_bonusRequestInFlight || _bonusRewardClaimed || request == null || _tapAction == null)
                return;

            _bonusRequestInFlight = true;
            CoinFlySource = _rewardedCoinButton.transform as RectTransform;
            SetRewardedCoinButtonInteractable(false);

            RefreshBonusText();
            KillBonusAdDelay();
            request(2, OnBonusRewardFinished);
        }

        private void OnBonusRewardFinished(bool success)
        {
            if (this == null)
                return;

            _bonusRequestInFlight = false;
            _bonusRewardClaimed = success;
            if (_rewardedCoinButton == null)
            {
                if (success)
                    Continue();
                return;
            }

            SetRewardedCoinButtonInteractable(!success);
            // The button stays on screen: the bonus coins fly out of it before the popup closes.
            if (success)
                Continue();
        }

        private void SetRewardedCoinButtonInteractable(bool interactable)
        {
            if (_rewardedCoinButton == null)
                return;
            if (_rewardedCoinButton.TryGetComponent(out RewardedAdButton rewarded))
                rewarded.Interactable = interactable;
            else
                _rewardedCoinButton.interactable = interactable;
        }

        private void SetUnlockReward(int unlockedChipLevel, Material chipMaterial)
        {
            // var showReward =
            //     unlockedChipLevel >= 0 &&
            //     chipMaterial != null &&
            //     _unlockRewardRoot != null &&
            //     _unlockChipView != null;
            // if (_unlockRewardRoot != null)
            //     _unlockRewardRoot.SetActive(showReward);
            // if (_chipPreviewCamera != null)
            //     _chipPreviewCamera.enabled = showReward;
            // if (!showReward)
            // {
            //     StopRewardAnimation();
            //     return;
            // }


            // _unlockChipView.Initialize(token, new[] { chipMaterial });
            FramePreviewCamera();

            PlayRewardAnimation();
        }

        private void FramePreviewCamera()
        {
            // if (_chipPreviewCamera == null || _unlockChipView == null)
            //     return;
            //
            // var renderers = _unlockChipView.GetComponentsInChildren<Renderer>(true);
            // if (renderers.Length == 0)
            //     return;
            //
            // var bounds = renderers[0].bounds;
            // for (var i = 1; i < renderers.Length; i++)
            //     bounds.Encapsulate(renderers[i].bounds);
            //
            // var largestExtent = Mathf.Max(bounds.extents.x, bounds.extents.y);
            // _chipPreviewCamera.orthographicSize = Mathf.Max(0.01f, largestExtent * 1.45f);
            // _chipPreviewCamera.transform.SetPositionAndRotation(
            //     new Vector3(
            //         bounds.center.x,
            //         bounds.center.y,
            //         bounds.min.z - Mathf.Max(0.1f, bounds.size.z * 3f)),
            //     Quaternion.identity);
            // _chipPreviewCamera.nearClipPlane = 0.001f;
            // _chipPreviewCamera.farClipPlane = Mathf.Max(1f, bounds.size.z * 8f);
        }

        private void PlayRewardAnimation()
        {
            StopRewardAnimation();

            if (_rotatingGlow != null)
            {
                _rotatingGlow.localRotation = Quaternion.identity;
                _rotatingGlow
                    .DOLocalRotate(new Vector3(0f, 0f, -360f), _glowRotationDuration, RotateMode.FastBeyond360)
                    .SetEase(Ease.Linear)
                    .SetUpdate(true)
                    .SetLoops(-1);
            }

            if (_secondaryRotatingGlow != null)
            {
                _secondaryRotatingGlow.localRotation = Quaternion.identity;
                _secondaryRotatingGlow
                    .DOLocalRotate(new Vector3(0f, 0f, 360f), _glowRotationDuration, RotateMode.FastBeyond360)
                    .SetEase(Ease.Linear)
                    .SetUpdate(true)
                    .SetLoops(-1);
            }

            // if (_unlockChipPivot == null)
            //     return;
            //
            // _chipBaseScale = _unlockChipPivot.localScale;
            // _unlockChipPivot.localScale = Vector3.zero;
            // _unlockChipView.transform.localRotation = Quaternion.identity;
            // _unlockChipView.transform
                // .DOLocalRotate(
                //     new Vector3(0f, -360f, 0f),
                //     _chipRotationDuration,
                //     RotateMode.FastBeyond360)
                // .SetEase(Ease.Linear)
                // .SetLoops(-1, LoopType.Restart);
            // _rewardSequence = DOTween.Sequence()
            //     .Append(_unlockChipPivot.DOScale(_chipBaseScale, _chipPopDuration).SetEase(Ease.OutBack))
            //     .Append(_unlockChipPivot.DOPunchScale(
            //         _chipBaseScale * _chipPulseStrength,
            //         0.8f,
            //         4,
            //         0.4f))
            //     .SetLoops(-1, LoopType.Restart)
            //     .OnKill(() =>
            //     {
            //         // if (_unlockChipPivot != null)
            //         //     _unlockChipPivot.localScale = _chipBaseScale;
            //     });
        }

        private void PlayConfirmAnimation()
        {
            if (_confirmIndicator == null)
                return;

            StopConfirmAnimation();
            _confirmIndicator.alpha = 1f;
            DOTween.To(
                    () => _confirmIndicator.alpha,
                    value => _confirmIndicator.alpha = value,
                    _minimumFadeAlpha,
                    Mathf.Max(0.05f, _fadeDuration))
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetTarget(_confirmIndicator);
        }

        private void StopConfirmAnimation()
        {
            if (_confirmIndicator == null)
                return;

            DOTween.Kill(_confirmIndicator);
            _confirmIndicator.alpha = 1f;
        }

        private void StopRewardAnimation()
        {
            _rewardSequence?.Kill();
            _rewardSequence = null;
            _rotatingGlow?.DOKill();
            _secondaryRotatingGlow?.DOKill();
            // _unlockChipPivot?.DOKill();
            // _unlockChipView?.transform.DOKill();
        }

        private void OnDisable()
        {
            RestoreHeldWinParts();
            ResetWinMotion();
            KillFeatureProgress();
            StopRewardAnimation();
        }

        private void OnDestroy()
        {
            StopWinTweens();
            _rewardedCoinButton?.onClick.RemoveListener(RequestBonusReward);
            _continueButton?.onClick.RemoveListener(OnContinueClicked);
            _closeButton?.onClick.RemoveListener(OnContinueClicked);
            KillBonusAdDelay();
            KillFeatureProgress();
            StopConfirmAnimation();
            StopRewardAnimation();
        }
    }
}
