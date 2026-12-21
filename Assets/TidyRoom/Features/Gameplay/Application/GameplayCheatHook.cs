namespace Game.Application
{
    /// <summary>What the running Gameplay screen lets the cheat menu do (D-048). Each returns false when it cannot right now
    /// (a dialog or ad is up).</summary>
    public interface IGameplayCheatTarget
    {
        bool CheatWin();
        bool CheatLose();
        /// <summary>One good tap, as a careful player would make it.</summary>
        bool CheatTap();
        /// <summary>Redraw the HUD after the save was changed from outside.</summary>
        void CheatRefresh();
        /// <summary>Draw (or hide) the level's safe area and the screen's frame over the room.</summary>
        void CheatShowSafeArea(bool on);
        /// <summary>Zoom the room by this factor (within the level's limits): for the Editor's Device Simulator, which has
        /// no wheel and no second finger.</summary>
        void CheatZoom(float factor);
    }

    /// <summary>
    /// Root-scope meeting point between the Gameplay screen (scene scope) and the cheat menu (root): the screen attaches
    /// itself while it is up, the menu calls through. Registered in every build; nothing calls it without the menu.
    /// </summary>
    public sealed class GameplayCheatHook
    {
        private IGameplayCheatTarget _target;

        public bool InGameplay => _target != null;

        public void Attach(IGameplayCheatTarget target)
        {
            _target = target;
            if (SafeAreaShown) target.CheatShowSafeArea(true);
        }

        public void Detach(IGameplayCheatTarget target)
        {
            if (ReferenceEquals(_target, target)) _target = null;
        }

        public bool Win() => _target != null && _target.CheatWin();
        public bool Lose() => _target != null && _target.CheatLose();
        public bool Tap() => _target != null && _target.CheatTap();
        public void Refresh() => _target?.CheatRefresh();

        /// <summary>The safe area overlay: kept here so a level started later shows it too.</summary>
        public bool SafeAreaShown { get; private set; }

        public void Zoom(float factor) => _target?.CheatZoom(factor);

        public void ShowSafeArea(bool on)
        {
            SafeAreaShown = on;
            _target?.CheatShowSafeArea(on);
        }
    }
}
