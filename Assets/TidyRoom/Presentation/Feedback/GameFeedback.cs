using System;
using ClassicSpins.PrototypeFramework.Domain;
using ClassicSpins.PrototypeFramework.Presentation;
using Game.Application;
using Game.Gen;
using Game.Views;

namespace Game.Presentation
{
    /// <summary>
    /// GDD v2.0 §9, D-043: the sound and haptic of each game moment, behind the player's Sound / Music / Haptics
    /// settings. A clip is an Addressable at its key's value (<c>Content/Audio/</c>); a key with no clip is warned once
    /// by the framework's <c>AudioService</c> and stays quiet. Session-long: the music carries across screens, and
    /// every <see cref="UiKit"/> button click plays <c>sfx_ui_click</c> with a light tap.
    /// </summary>
    public sealed class GameFeedback : IDisposable
    {
        private readonly IAudioService _audio;
        private readonly IHapticService _haptics;
        private readonly IProgressStore _store;
        private AudioKey _music;
        private bool _hasMusic;

        public GameFeedback(IAudioService audio, IHapticService haptics, IProgressStore store)
        {
            _audio = audio; _haptics = haptics; _store = store;
            UiKit.Clicked += Click;
            ApplySettings();
        }

        /// <summary>Push the saved Sound / Music / Haptics toggles to the buses and the haptic engine.</summary>
        public void ApplySettings()
        {
            var s = _store.Settings;
            _audio.Mute(AudioBus.Sfx, !s.Sound);
            _audio.Mute(AudioBus.UI, !s.Sound);
            _audio.Mute(AudioBus.Music, !s.Music);
            _haptics.SetEnabled(s.Haptics);
        }

        /// <summary>Start a track unless it is already the one playing (Home ↔ dialogs keep the music going).</summary>
        public void Music(AudioKey key)
        {
            if (_hasMusic && _music.Equals(key)) return;
            _music = key; _hasMusic = true;
            _audio.PlayMusic(key);
        }

        public void Click() => Play(AudioKeys.SfxUiClick, HapticType.Light);
        public void Unlocked() => Play(AudioKeys.SfxUnlock);

        // gameplay: sound and haptic strength of each moment (light / medium / heavy)
        /// <summary>A free item was tapped and flies off.</summary>
        public void ItemPicked()
        {
            _audio.PlaySfx(AudioKeys.SfxChipFly, PickVolume);
            _haptics.Play(HapticType.Light);
        }

        private const float PickVolume = 0.4f;

        /// <summary>An item landed in its box.</summary>
        public void ItemBoxed() => _audio.PlaySfx(AudioKeys.SfxCardLandTarget);
        /// <summary>An item landed in the waiting tray.</summary>
        public void ItemTrayed() => _audio.PlaySfx(AudioKeys.SfxTilePop);
        /// <summary>A tap on an item that something still lies on.</summary>
        public void ItemCovered() => Play(AudioKeys.SfxTap, HapticType.Light);
        /// <summary>A cabinet's drawer comes out (designer GDD 4 "Drawer Pop"): the tile pop, not yet a sound of its own.</summary>
        public void DrawerOpened() => Play(AudioKeys.SfxTilePop, HapticType.Light);
        /// <summary>A locked tray place opened (designer GDD 4 "Slot Unlock").</summary>
        public void TraySlotUnlocked() => Play(AudioKeys.SfxUnlock, HapticType.Medium);
        /// <summary>A tied pair was picked (designer GDD 4 "Ribbon Snap"): the tile pop, not yet a sound of its own.</summary>
        public void RibbonSnapped() => Play(AudioKeys.SfxTilePop, HapticType.Light);
        /// <summary>One tray place left (designer GDD 1.2): the hard level's alarm, not yet a sound of its own.</summary>
        public void TrayWarning() => Play(AudioKeys.SfxHardLevel, HapticType.Medium);
        /// <summary>A box is full and leaves.</summary>
        public void BoxCompleted() => Play(AudioKeys.SfxTargetComplete, HapticType.Medium);
        /// <summary>The room is clean and glitters, before the win popup (Ethan's clip, 2026-12-29).</summary>
        public void RoomCleaned() => Play(AudioKeys.SfxRoomClean, HapticType.Medium);
        /// <summary>The tray was cleared by Play On.</summary>
        public void TrayCleared() => Play(AudioKeys.SfxContainerClear, HapticType.Medium);
        /// <summary>Hard Level: the "Hard Level" warning came up before a hard level (Nhu's clip, 2026-12-16).</summary>
        public void HardLevelShown() => _audio.PlaySfx(AudioKeys.SfxHardLevel);

        public void Coins() => Play(AudioKeys.SfxCoin);
        private static readonly AudioKey[] WinVoices =
        {
            AudioKeys.SfxWinGood, AudioKeys.SfxWinGreat, AudioKeys.SfxWinAwesome, AudioKeys.SfxWinFantastic
        };
        public void Won(int tier = 0) => Play(WinVoices[Math.Max(0, Math.Min(tier, WinVoices.Length - 1))], HapticType.Heavy);
        public void Lost() => Play(AudioKeys.SfxLose, HapticType.Heavy);

        private void Play(AudioKey sfx, HapticType? haptic = null)
        {
            _audio.PlaySfx(sfx);
            if (haptic.HasValue) _haptics.Play(haptic.Value);
        }

        public void Dispose()
        {
            UiKit.Clicked -= Click;
        }
    }
}
