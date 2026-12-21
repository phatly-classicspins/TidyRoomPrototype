using System.Collections.Generic;
using ClassicSpins.PrototypeFramework.Application;
using ClassicSpins.PrototypeFramework.Domain;

namespace Game.Application
{
    /// <summary>
    /// The facts progression reports once they are saved. Progression never calls <see cref="IAnalytics"/>
    /// itself (AR-25); <see cref="GameTracking"/> is the one place that turns them into events.
    /// </summary>
    public interface IProgressFacts
    {
        void FirstClear(int level);
        /// <summary>D-061: <paramref name="value"/> of a currency (<see cref="TrackingNames"/>) came in, and why.</summary>
        void Earned(string currency, long value, string placement);
        /// <summary>D-061: <paramref name="value"/> of a currency went out, and on what.</summary>
        void Spent(string currency, long value, string placement);
    }
}
