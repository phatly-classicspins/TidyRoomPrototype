// Guarded for the same reason as IosExportCompliance: UnityEditor.iOS.Xcode only exists
// when the iOS build support module is installed.
#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
using UnityEngine;

namespace ClassicSpins.BuildTools
{
    /// <summary>
    /// Marks development builds for Firebase Analytics DebugView by writing
    /// <c>FIRAnalyticsDebugEnabled</c> into the exported Info.plist. Firebase itself ignores
    /// this key; <c>Plugins/iOS/FlickSortFirebaseDebug.mm</c> reads it at launch and sets the
    /// defaults Firebase does read. The usual way is running from Xcode with
    /// <c>-FIRDebugEnabled</c>, which builds made on CI and installed over TestFlight or
    /// ad-hoc never get.
    ///
    /// <c>-FIRDebugEnabled</c> is also written as a key, as the team asked to try; the native
    /// side accepts either one.
    ///
    /// Release builds get the keys removed rather than just skipped: an Append export keeps
    /// the previous Info.plist, and a shipped build in debug mode would keep its events out
    /// of the normal Analytics reports.
    /// </summary>
    public class IosFirebaseDebugView : IPostprocessBuildWithReport
    {
        public const string PlistKey = "FIRAnalyticsDebugEnabled";
        public const string LaunchArgumentKey = "-FIRDebugEnabled";

        private static readonly string[] Keys = { PlistKey, LaunchArgumentKey };

        /// <summary>Same late order as IosExportCompliance, for the same reason.</summary>
        public int callbackOrder => 1000;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS)
                return;

            bool development = (report.summary.options & BuildOptions.Development) != 0;
            string plistPath = Path.Combine(report.summary.outputPath, "Info.plist");
            Apply(plistPath, development);

            string keys = string.Join(", ", Keys);
            Debug.Log(development
                ? $"[BuildTools] Set {keys}=true in {plistPath}."
                : $"[BuildTools] Removed {keys} from {plistPath} (not a development build).");
        }

        /// <summary>
        /// Sets or removes the keys in the plist at <paramref name="plistPath"/>, leaving every
        /// other entry untouched.
        /// </summary>
        public static void Apply(string plistPath, bool enabled)
        {
            if (!File.Exists(plistPath))
            {
                throw new BuildFailedException(
                    $"No Info.plist at {plistPath}, so {PlistKey} could not be written.");
            }

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            foreach (string key in Keys)
            {
                if (enabled)
                    plist.root.SetBoolean(key, true);
                else if (plist.root.values.ContainsKey(key))
                    plist.root.values.Remove(key);
            }
            plist.WriteToFile(plistPath);
        }
    }
}
#endif
