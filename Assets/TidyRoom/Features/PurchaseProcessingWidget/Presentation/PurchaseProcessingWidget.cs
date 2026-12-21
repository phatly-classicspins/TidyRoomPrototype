using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;
using ClassicSpins.PrototypeFramework.Presentation;
using Game.Gen;
using Game.Views;
namespace Game.Presentation
{
    // Transaction-owned: disposed before presenting success/failure, including cancellation/exception paths.
    public sealed class PurchaseProcessingWidget : IDisposable
    {
        private readonly IAssetService _assets;
        private readonly IRenderLayerRegistry _layers;
        private readonly ILocalizationService _loc;
        private GameObject _prefab, _instance;
        private bool _disposed;
        public PurchaseProcessingWidget(IAssetService assets, IRenderLayerRegistry layers, ILocalizationService loc)
        { _assets = assets; _layers = layers; _loc = loc; }
        public async UniTask CreateAsync(CancellationToken ct)
        {
            _prefab = await _assets.LoadAsync(AssetKeys.PurchaseProcessingWidget, ct);
            if (_disposed) { Release(); return; }
            try
            {
                ct.ThrowIfCancellationRequested();
                _instance = UnityEngine.Object.Instantiate(_prefab, _layers.GetHost(RenderLayers.Popup), false);
                _layers.Stamp(_instance, RenderLayers.Popup, sortingOrder: 90);
                var view = _instance.GetComponent<PurchaseProcessingView>();
                view.SetMessage(_loc.Get(LocKeys.PurchaseProcessing));
                view.SetVisible(true);
            }
            catch { Dispose(); throw; }
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_instance != null) { _instance.SetActive(false); UnityEngine.Object.Destroy(_instance); _instance = null; }
            Release();
        }
        private void Release() { if (_prefab != null) { _assets.Release(_prefab); _prefab = null; } }
    }
}

