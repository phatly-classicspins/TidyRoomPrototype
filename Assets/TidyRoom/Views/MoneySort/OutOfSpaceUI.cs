using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    public sealed class OutOfSpaceOffer
    {
        public int CoinPrice { get; }
        public int CurrentMoney { get; }
        public Action BuyWithCoins { get; }
        public Action WatchAd { get; }
        public Action Close { get; }
        public bool PlayIntro { get; }

        public OutOfSpaceOffer(int coinPrice, int currentMoney,
            Action buyWithCoins, Action watchAd, Action close, bool playIntro = true)
        {
            CoinPrice = coinPrice;
            CurrentMoney = currentMoney;
            BuyWithCoins = buyWithCoins;
            WatchAd = watchAd;
            Close = close;
            PlayIntro = playIntro;
        }
    }

    public sealed class OutOfSpaceUI : UIBase
    {
        private bool _moneySortInitialized;
        [SerializeField] private TextMeshProUGUI coinPriceText;
        [SerializeField] private Button coinButton;
        [SerializeField] private Button adButton;
        [SerializeField] private Sprite _availableAdButtonSprite;
        [SerializeField] private Sprite _unavailableAdButtonSprite;
        [SerializeField] private Vector2 _unavailableAdButtonSize;
        private Vector2 _availableAdButtonSize;
        [SerializeField] private Button closeButton;
        [SerializeField] private RectTransform introBanner;
        [SerializeField] private RectTransform popupCard;
        [SerializeField] private CanvasGroup popupCanvasGroup;
        [SerializeField] private Image backdrop;
        [SerializeField, Min(0f)] private float bannerEnterDuration = 0.55f;
        [SerializeField, Min(0f)] private float bannerHoldDuration = 0.65f;
        [SerializeField, Min(0f)] private float bannerExitDuration = 0.3f;

        [SerializeField] private Button _tutorialOkButton;
        [SerializeField] private Image _boosterCoinIcon, _boosterAdIcon;
        [SerializeField] private TMP_Text _boosterCoinQuantity, _boosterAdQuantity;
        [SerializeField] private TMP_Text _offerTitle;
        [SerializeField] private Material _boosterTitleMaterial;
        [SerializeField] private TMP_ColorGradient _boosterTitleGradient;
        [SerializeField] private RectTransform _coinSymbol;
        [SerializeField] private Vector2 _boosterCoinSymbolPosition;
        [SerializeField] private Vector2 _boosterCardPosition;
        [SerializeField] private Vector4 _boosterCoinPriceMargin;
        [SerializeField] private Vector4 _boosterAdLabelMargin;
        [SerializeField] private float _boosterAdLabelFontSize;
        [Header("Element explanation layout")]
        [SerializeField] private Vector2 _elementCardPosition;
        [SerializeField] private Vector4 _elementPreviewLayout;
        [SerializeField] private Vector4 _elementMessageLayout;
        [SerializeField] private Vector2 _elementOkPosition;
        private Action _tutorialContinue;

        private OutOfSpaceOffer offer;
        private Image picture;
        private readonly System.Collections.Generic.List<GameObject> pictureHid = new();   // preview parts the picture took the place of
        private Sequence introSequence;
        private Vector2 bannerTargetPosition;
        private float backdropAlpha;
        private bool appearanceCached;

        private void Awake()
        {
            CacheAppearance();
        }

        private void CacheAppearance()
        {
            if (appearanceCached) return;
            bannerTargetPosition = introBanner.anchoredPosition;
            backdropAlpha = backdrop.color.a;
            _availableAdButtonSize = ((RectTransform)adButton.transform).sizeDelta;
            appearanceCached = true;
        }

        public override void Init(object manager)
        {
            if (_moneySortInitialized) return;
            _moneySortInitialized = true;
            base.Init(manager);
            coinButton.onClick.AddListener(OnCoinClicked);
            adButton.onClick.AddListener(OnAdClicked);
            closeButton.onClick.AddListener(OnCloseClicked);
            if (_tutorialOkButton != null) _tutorialOkButton.onClick.AddListener(OnTutorialContinue);
        }

        public override void SetData(params object[] data)
        {
            offer = data.Length > 0 ? data[0] as OutOfSpaceOffer : null;
            if (offer == null) return;

            coinPriceText.text = offer.CoinPrice.ToString("N0");
            // Short on coins the button stays tappable: it opens the Shop (GDD 6.2).
            coinButton.interactable = offer.BuyWithCoins != null;
            RewardedAdButton.Bind(adButton, AdsPlacement.OutOfSpace, offer.WatchAd != null);
            SetAdAvailable(offer.WatchAd != null && RewardedAdButton.IsAvailable(AdsPlacement.OutOfSpace));
            // CardSlot shows this offer modeless (no framework dim, so the banner drops over the bright board): the source's own
            // full-screen backdrop is the dim and the input gate, whatever an instance override left it as
            backdrop.enabled = true;
            backdrop.raycastTarget = true;
            if (offer.PlayIntro)
            {
                // the dialog is on screen before Show() runs the intro: start dark-free, card hidden, so nothing flashes first
                CacheAppearance();
                SetBackdropAlpha(0f);
                popupCanvasGroup.alpha = 0f;
                popupCard.gameObject.SetActive(false);
            }
        }

        public override void Show()
        {
            CacheAppearance();
            base.Show();
            introSequence?.Kill();
            introSequence = null;
            if (offer?.PlayIntro != true)
            {
                ShowPopupImmediately();
                return;
            }

            popupCard.gameObject.SetActive(false);
            introBanner.gameObject.SetActive(true);
            popupCanvasGroup.alpha = 0f;
            SetBackdropAlpha(0f);

            var parent = (RectTransform)introBanner.parent;
            var offscreenY = parent.rect.height * 0.5f + introBanner.rect.height + 40f;
            introBanner.anchoredPosition = new Vector2(bannerTargetPosition.x, offscreenY);

            introSequence = DOTween.Sequence().SetUpdate(true)
                .Append(DOTween.To(
                    () => introBanner.anchoredPosition,
                    position => introBanner.anchoredPosition = position,
                    bannerTargetPosition,
                    bannerEnterDuration).SetEase(Ease.OutBack))
                .AppendInterval(bannerHoldDuration)
                .Append(DOTween.To(
                    () => introBanner.anchoredPosition.y,
                    y =>
                    {
                        var position = introBanner.anchoredPosition;
                        position.y = y;
                        introBanner.anchoredPosition = position;
                    },
                    offscreenY,
                    bannerExitDuration).SetEase(Ease.InBack))
                .AppendCallback(() =>
                {
                    introBanner.gameObject.SetActive(false);
                    popupCard.gameObject.SetActive(true);
                    popupCard.localScale = Vector3.one * 0.88f;
                })
                .Append(DOTween.To(() => backdrop.color.a, SetBackdropAlpha, backdropAlpha, 0.25f))
                .Join(DOTween.To(
                    () => popupCanvasGroup.alpha,
                    alpha => popupCanvasGroup.alpha = alpha,
                    1f,
                    0.25f))
                .Join(popupCard.DOScale(1f, 0.3f).SetEase(Ease.OutBack))
                .OnComplete(() => introSequence = null);
        }

        public override void Hide()
        {
            StopIntro();
            offer = null;
            base.Hide();
        }

        private void ShowPopupImmediately()
        {
            introBanner.gameObject.SetActive(false);
            introBanner.anchoredPosition = bannerTargetPosition;
            popupCard.gameObject.SetActive(true);
            popupCard.localScale = Vector3.one;
            popupCanvasGroup.alpha = 1f;
            SetBackdropAlpha(backdropAlpha);
        }

        private void StopIntro()
        {
            introSequence?.Kill();
            introSequence = null;
        }

        private void SetBackdropAlpha(float alpha)
        {
            var color = backdrop.color;
            color.a = alpha;
            backdrop.color = color;
        }

        private void OnDisable()
        {
            StopIntro();
        }

        /// <summary>Show <paramref name="sprite"/> where the tray preview is (the booster purchase offer); null brings the
        /// preview back.</summary>
        public void SetBoosterPresentation(Sprite sprite, string coinQuantity, string adQuantity)
        {
            SetPicture(sprite);
            popupCard.anchoredPosition = _boosterCardPosition;
            if (_boosterCoinIcon != null) { _boosterCoinIcon.sprite = sprite; _boosterCoinIcon.gameObject.SetActive(true); }
            if (_boosterAdIcon != null) { _boosterAdIcon.sprite = sprite; _boosterAdIcon.gameObject.SetActive(true); }
            if (_boosterCoinQuantity != null) _boosterCoinQuantity.text = coinQuantity;
            if (_boosterAdQuantity != null) _boosterAdQuantity.text = adQuantity;
            if (_offerTitle != null && _boosterTitleMaterial != null) _offerTitle.fontSharedMaterial = _boosterTitleMaterial;
            if (_offerTitle != null && _boosterTitleGradient != null) _offerTitle.colorGradientPreset = _boosterTitleGradient;
            if (_coinSymbol != null) _coinSymbol.anchoredPosition = _boosterCoinSymbolPosition;
            coinPriceText.margin = _boosterCoinPriceMargin;
            var adLabel = adButton.GetComponentInChildren<TMP_Text>(true);
            if (adLabel != null && _boosterAdLabelFontSize > 0f)
            {
                adLabel.margin = _boosterAdLabelMargin;
                adLabel.fontSize = _boosterAdLabelFontSize;
                // The localized caption enables TMP auto-size; keep it inside this authored booster slot.
                adLabel.fontSizeMax = _boosterAdLabelFontSize;
                adLabel.fontSizeMin = Mathf.Min(adLabel.fontSizeMin, _boosterAdLabelFontSize);
            }
        }

        /// <summary>The covered-item explanation uses the existing tutorial card and close/OK flow.</summary>
        public void SetElementPresentation(Sprite sprite)
        {
            var preview = (RectTransform)FindDeep(popupCard, "SlotPreview");
            if (preview != null)
            {
                preview.anchoredPosition = new Vector2(_elementPreviewLayout.x, _elementPreviewLayout.y);
                preview.sizeDelta = new Vector2(_elementPreviewLayout.z, _elementPreviewLayout.w);
            }
            SetBoosterPresentation(sprite, string.Empty, string.Empty);
            popupCard.anchoredPosition = _elementCardPosition;
            if (sprite == null && preview != null)
                foreach (Transform child in preview) child.gameObject.SetActive(false);
            var message = FindDeep(popupCard, "Message") as RectTransform;
            if (message != null)
            {
                message.anchoredPosition = new Vector2(_elementMessageLayout.x, _elementMessageLayout.y);
                message.sizeDelta = new Vector2(_elementMessageLayout.z, _elementMessageLayout.w);
            }
            if (_tutorialOkButton != null)
                ((RectTransform)_tutorialOkButton.transform).anchoredPosition = _elementOkPosition;
        }

        public void SetTutorialIntro(Action onContinue, string okLabel)
        {
            _tutorialContinue = onContinue;
            coinButton.gameObject.SetActive(false);
            adButton.gameObject.SetActive(false);
            if (_tutorialOkButton == null) return;
            _tutorialOkButton.gameObject.SetActive(true);
            _tutorialOkButton.GetComponentInChildren<TMP_Text>(true).text = okLabel;
        }

        private void OnTutorialContinue() => _tutorialContinue?.Invoke();

        public void SetPicture(Sprite sprite)
        {
            var preview = FindDeep(popupCard, "SlotPreview");
            if (preview == null) return;
            preview.gameObject.SetActive(true);
            if (sprite == null)   // the preview as authored: its switched-off parts are old art
            {
                foreach (var part in pictureHid) part.SetActive(true);
                pictureHid.Clear();
                if (picture != null) picture.gameObject.SetActive(false);
                return;
            }

            foreach (Transform child in preview)
            {
                if (!child.gameObject.activeSelf) continue;
                child.gameObject.SetActive(false);
                pictureHid.Add(child.gameObject);
            }

            if (picture == null)
            {
                var go = new GameObject("Picture", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = preview.gameObject.layer };
                var rect = (RectTransform)go.transform;
                var from = (RectTransform)preview;
                rect.SetParent(from.parent, false);
                rect.SetSiblingIndex(from.GetSiblingIndex() + 1);
                rect.anchorMin = from.anchorMin;
                rect.anchorMax = from.anchorMax;
                rect.pivot = from.pivot;
                rect.anchoredPosition = from.anchoredPosition;
                float side = Mathf.Min(260f, Mathf.Min(from.rect.width, from.rect.height));
                rect.sizeDelta = new Vector2(side, side);
                picture = go.GetComponent<Image>();
                picture.preserveAspect = true;
                picture.raycastTarget = false;
            }

            picture.sprite = sprite;
            picture.gameObject.SetActive(true);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>Whether a rewarded ad is loaded for the Free button: not loaded ⇒ grey "No ads available"; loaded ⇒ the
        /// button as authored. The caller re-reads the fill while the popup is up (QA RV-03).</summary>
        public void SetAdAvailable(bool available)
        {
            if (adButton == null) return;
            CacheAppearance();
            if (_unavailableAdButtonSize.x > 0f)
                ((RectTransform)adButton.transform).sizeDelta = available ? _availableAdButtonSize : _unavailableAdButtonSize;
            if (adButton.TryGetComponent(out RewardedAdButton rewarded)) rewarded.SetAvailability(available);
            var sprite = available ? _availableAdButtonSprite : _unavailableAdButtonSprite;
            if (sprite != null) adButton.image.sprite = sprite;
        }

        private void OnCoinClicked() => offer?.BuyWithCoins?.Invoke();
        private void OnAdClicked() => offer?.WatchAd?.Invoke();
        private void OnCloseClicked() => offer?.Close?.Invoke();

        private void OnDestroy()
        {
            StopIntro();
            if (coinButton != null) coinButton.onClick.RemoveListener(OnCoinClicked);
            if (adButton != null) adButton.onClick.RemoveListener(OnAdClicked);
            if (closeButton != null) closeButton.onClick.RemoveListener(OnCloseClicked);
            if (_tutorialOkButton != null) _tutorialOkButton.onClick.RemoveListener(OnTutorialContinue);
        }
    }
}
