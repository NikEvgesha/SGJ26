using System;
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

            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            CopyBugReportEndpoint(local,summary.outputPath);

            // The existing Steam playtest setup is specific to 64-bit Windows.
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

        private static void CopyBugReportEndpoint(string localAppData,string outputPath)
        {
            const string file="BugReportEndpoint.txt";
            if (string.IsNullOrEmpty(localAppData)) return;
            var source=Path.Combine(localAppData,"TerraMorphing",file);
            try
            {
                if (!File.Exists(source) || string.IsNullOrWhiteSpace(File.ReadAllText(source)))
                {
                    Debug.LogWarning("Local BugReportEndpoint.txt missing or empty. Existing report settings left unchanged.");
                    return;
                }

                var data=Path.GetFileNameWithoutExtension(outputPath)+"_Data";
                var streaming=Path.Combine(Path.GetDirectoryName(outputPath),data,"StreamingAssets");
                Directory.CreateDirectory(streaming);
                File.Copy(source,Path.Combine(streaming,file),true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Keep configuration contents and exception details out of the build log.
                Debug.LogWarning("Could not copy BugReportEndpoint.txt. Check access to the local file and build directory.");
            }
        }
    }
}
