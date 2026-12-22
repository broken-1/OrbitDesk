using System.Reflection;

[assembly: AssemblyTitle("星团 · OrbitDesk")]
[assembly: AssemblyProduct("星团 · OrbitDesk")]
[assembly: AssemblyVersion(Orbit.AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(Orbit.AppInfo.Version + ".0")]
[assembly: AssemblyInformationalVersion(Orbit.AppInfo.Version)]

namespace Orbit {
    static class AppInfo {
        public const string Version = "1.2.0";
        public const string Tag = "v" + Version;
        public const string ReleasesUrl = "https://github.com/broken-1/OrbitDesk/releases";
        public const string LatestReleaseApi = "https://api.github.com/repos/broken-1/OrbitDesk/releases/latest";
    }
}
