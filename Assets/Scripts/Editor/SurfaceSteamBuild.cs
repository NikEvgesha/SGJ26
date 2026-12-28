using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LittlePlanet.Editor
{
    internal sealed class SurfaceSteamBuild : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            var summary=report.summary;
            if (summary.platform!=BuildTarget.StandaloneWindows64 && summary.platform!=BuildTarget.StandaloneWindows) return;
            CopyBugReportEndpoint(summary.outputPath);

            // Keep the Steam playtest setup and license handling limited to Windows x64.
            if (summary.platform!=BuildTarget.StandaloneWindows64) return;
            var folder=Path.GetDirectoryName(summary.outputPath);
            var appId=Path.Combine(folder,"steam_appid.txt");
            if ((summary.options & BuildOptions.Development)!=0)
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

        private static void CopyBugReportEndpoint(string outputPath)
        {
            const string fileName="BugReportEndpoint.txt";
            var local=System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) return;
            var source=Path.Combine(local,"TerraMorphing",fileName);
            if (!File.Exists(source)) return;

            var dataFolder=Path.GetFileNameWithoutExtension(outputPath)+"_Data";
            var streamingAssets=Path.Combine(Path.GetDirectoryName(outputPath),dataFolder,"StreamingAssets");
            Directory.CreateDirectory(streamingAssets);
            File.Copy(source,Path.Combine(streamingAssets,fileName),true);
        }
    }
}
