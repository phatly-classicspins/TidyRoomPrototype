using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Views
{
    public sealed class RestorePurchaseUI : UIBase
    {
        [SerializeField] private TMP_Text _title;
        [SerializeField] private TMP_Text _message;
        [SerializeField] private TMP_Text _okLabel;
        [SerializeField] private Button _okButton;
        [SerializeField] private Button _closeButton;
        private bool _initialized;
        private Action _close;

        public override void Init(object manager)
        {
            if (_initialized) return;
            _initialized = true;
            base.Init(manager);
            _okButton.onClick.AddListener(OnClose);
            if (_closeButton != null) _closeButton.onClick.AddListener(OnClose);
        }

        public void Bind(string title, string message, string ok, Action close)
        {
            _title.text = title;
            _message.text = message;
            _okLabel.text = ok;
            _close = close;
        }

        private void OnClose()
        {
            var close = _close;
            _close = null;
            close?.Invoke();
        }

        private void OnDestroy()
        {
            if (_okButton != null) _okButton.onClick.RemoveListener(OnClose);
            if (_closeButton != null) _closeButton.onClick.RemoveListener(OnClose);
        }
    }
}
