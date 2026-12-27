// The one place for the app version. The release workflow checks that the git tag matches it.
using System.Reflection;

[assembly: AssemblyTitle("MissionManager")]
[assembly: AssemblyProduct("MissionManager")]
[assembly: AssemblyCompany("blitzkneisser")]
[assembly: AssemblyCopyright("Copyright (c) 2026 blitzkneisser, MIT License")]
[assembly: AssemblyVersion(MissionManager.AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(MissionManager.AppInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(MissionManager.AppInfo.Version)]

namespace MissionManager
{
    public static class AppInfo
    {
        public const string Version = "2.2.0";
        public const string Repo = "blitzkneisser/dcs-mission-manager";
        public const string ManifestUrl = "https://github.com/" + Repo + "/releases/latest/download/manifest.json";
        public const string BlocksApiUrl = "https://api.github.com/repos/" + Repo + "/contents/blocks?ref=main";
    }
}
