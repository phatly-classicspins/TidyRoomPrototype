using System;
using System.Collections.Generic;
using Game.Domain;

namespace Game.Application
{
    /// <summary>
    /// One attempt at a level: the rules (<see cref="LevelState"/>) plus the save that lets a closed app go on where it stopped
    /// (GDD §5). The same actions always give the same room, so the save is the list of actions.
    /// </summary>
    public sealed class RoomSession
    {
        private readonly IProgressStore _store;
        private readonly string _stamp;

        private RoomSession(int level, LevelState state, string stamp, IProgressStore store, bool resumed)
        {
            Level = level; State = state; _stamp = stamp; _store = store; Resumed = resumed;
        }

        /// <summary>The level as the player sees it; past the last file the content repeats, the number goes on.</summary>
        public int Level { get; }
        public LevelState State { get; }
        /// <summary>Picked up from the save rather than started now.</summary>
        public bool Resumed { get; }

        /// <summary>Go on with the saved attempt at <paramref name="level"/>, or start a new one when there is none, its level file
        /// changed, or it no longer replays.</summary>
        public static RoomSession Open(int level, LevelData data, string stamp, IProgressStore store)
        {
            var saved = store.Progress;
            if (saved.RoomLevel == level && saved.RoomStamp == stamp && saved.RoomActions.Count > 0 && Replay(data, saved.RoomActions) is { } state)
                return new RoomSession(level, state, stamp, store, resumed: true);
            return new RoomSession(level, new LevelState(data), stamp, store, resumed: false);
        }

        private static LevelState Replay(LevelData data, List<int> actions)
        {
            var state = new LevelState(data);
            var facts = new List<Fact>();
            foreach (int action in actions)
                if (!state.Apply(action, facts)) return null;
            return state.Status == LevelStatus.Won ? null : state;
        }

        /// <summary>Run one action (<see cref="LevelAction"/>) and report what happened, in order; empty when it is not allowed now.
        /// Saved at once, except the winning one: the win clears the attempt in its own save.</summary>
        public IReadOnlyList<Fact> Do(int action)
        {
            var facts = new List<Fact>();
            if (State.Apply(action, facts) && State.Status != LevelStatus.Won) Save();
            return facts;
        }

        // best effort: a save that fails costs the player at most the moves since the last one that worked
        private void Save()
        {
            var p = _store.Progress;
            p.RoomLevel = Level;
            p.RoomStamp = _stamp;
            p.RoomActions = new List<int>(State.Actions);
            try { _store.Save(); }
            catch (Exception) { /* see above */ }
        }
    }

    /// <summary>Opens and drops attempts for the Gameplay screen.</summary>
    public sealed class RoomSessions
    {
        private readonly ILevelCatalog _levels;
        private readonly IProgressStore _store;
        private readonly EconomyTuning _tuning;

        public RoomSessions(ILevelCatalog levels, IProgressStore store, EconomyTuning tuning)
        {
            _levels = levels; _store = store; _tuning = tuning;
        }

        public RoomSession Open(int level)
        {
            int content = _tuning.ContentLevel(level, _levels.Count);
            return RoomSession.Open(level, _levels.GetLevel(content), _levels.Stamp(content), _store);
        }

        /// <summary>The player left the attempt (restart or Home): the next one starts over.</summary>
        public void Forget()
        {
            if (_store.Progress.RoomLevel == 0) return;
            LevelProgressService.ForgetRoom(_store.Progress);
            try { _store.Save(); }
            catch (Exception) { /* the next save carries it */ }
        }
    }
}
