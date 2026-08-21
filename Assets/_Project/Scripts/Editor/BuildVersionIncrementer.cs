using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Bumps the Android version code before every player build.
    ///
    /// Without this every build ships as versionCode 1, which makes two different APKs
    /// indistinguishable to Android and to you — there is no way to tell from the device
    /// which build is installed. Google Play also rejects an upload whose version code has
    /// not increased (GDD 10), so this has to exist before the first submission regardless.
    /// </summary>
    public sealed class BuildVersionIncrementer : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android)
            {
                return;
            }

            PlayerSettings.Android.bundleVersionCode++;

            Debug.Log($"Emberglide: build {PlayerSettings.bundleVersion} " +
                      $"(versionCode {PlayerSettings.Android.bundleVersionCode})");
        }
    }
}
