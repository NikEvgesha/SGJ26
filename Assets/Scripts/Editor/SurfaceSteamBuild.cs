using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LittlePlanet.Editor
{
    // Match the FishInc Steam playtest setup only for local Windows development builds.
    internal sealed class SurfaceSteamBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform!=BuildTarget.StandaloneWindows64) return;
            var folder=Path.GetDirectoryName(report.summary.outputPath);
            var appId=Path.Combine(folder,"steam_appid.txt");
            if ((report.summary.options & BuildOptions.Development)!=0)
            {
                if (!File.Exists(appId)) File.WriteAllText(appId,"480\n");
            }
            else if (File.Exists(appId))
                Debug.LogWarning("Existing steam_appid.txt in output directory. Exclude it from the Steam upload.");

            foreach (var package in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
            {
                if (package.name!="com.rlabrecque.steamworks.net") continue;
                var notices=Directory.CreateDirectory(Path.Combine(folder,"ThirdPartyNotices","Steamworks.NET"));
                File.Copy(Path.Combine(package.resolvedPath,"LICENSE.md"),Path.Combine(notices.FullName,"LICENSE.md"),true);
                break;
            }
        }
    }
}
