using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace RaceFlagRGB.Updates
{
    /// <summary>
    /// Checks this project's GitHub releases for a newer version, and can install it.
    ///
    /// Safety: it only ever talks to GitHub over HTTPS, only for this one repository, and only installs
    /// a file that (a) is the release's RaceFlagRGB.dll asset, (b) matches the SHA-256 GitHub reports for
    /// it, and (c) really is a RaceFlagRGB assembly carrying the version the release says. The running
    /// DLL is renamed to .old (Windows allows that while it's loaded) and the new one takes its place;
    /// SimHub loads it on the next start, and the .old file is deleted then.
    /// </summary>
    public sealed class UpdateChecker
    {
        public const string Owner = "Jonesyj83";
        public const string Repo = "race-flag-rgb";
        public const string AssetName = "RaceFlagRGB.dll";
        public static string ReleasesPage => $"https://github.com/{Owner}/{Repo}/releases";

        private readonly string _latestReleaseApi;
        private readonly HttpClient _http;

        public UpdateChecker() : this($"https://api.github.com/repos/{Owner}/{Repo}/releases/latest") { }

        /// <summary>For tests: point at a stand-in server.</summary>
        public UpdateChecker(string latestReleaseApi)
        {
            _latestReleaseApi = latestReleaseApi;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd($"RaceFlagRGB/{CurrentVersion.ToString(3)}");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }

        public static Version CurrentVersion => typeof(UpdateChecker).Assembly.GetName().Version;

        // ---- results of the last check (read by the settings page) ----
        public Version LatestVersion { get; private set; }
        public string LatestTag { get; private set; }
        public string ReleaseUrl { get; private set; } = ReleasesPage;
        public string ReleaseNotes { get; private set; }
        public string DownloadUrl { get; private set; }
        public string Sha256 { get; private set; }
        public DateTime? LastCheckedUtc { get; private set; }
        public bool IsChecking { get; private set; }
        public bool IsInstalling { get; private set; }
        public bool InstalledPendingRestart { get; private set; }
        public string Status { get; private set; } = "Not checked yet";

        public bool UpdateAvailable => LatestVersion != null && LatestVersion > Normalize(CurrentVersion);
        public bool CanInstall => UpdateAvailable && DownloadUrl != null && !InstalledPendingRestart;

        public async Task CheckAsync()
        {
            if (IsChecking) return;
            IsChecking = true;
            Status = "Checking for updates...";
            try
            {
                using (var resp = await _http.GetAsync(_latestReleaseApi).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                    {
                        LatestVersion = null;
                        Status = "No releases published yet.";
                        return;
                    }
                    if (!resp.IsSuccessStatusCode)
                    {
                        Status = $"Couldn't check for updates (GitHub said {(int)resp.StatusCode}).";
                        return;
                    }
                    ApplyRelease(JObject.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false)));
                }
                LastCheckedUtc = DateTime.UtcNow;
                Status = InstalledPendingRestart ? $"Version {LatestTag} is installed. Restart SimHub to finish."
                    : UpdateAvailable ? $"Update available: {LatestTag} (you have v{CurrentVersion.ToString(3)})."
                    : $"You're up to date (v{CurrentVersion.ToString(3)}).";
            }
            catch (Exception ex)
            {
                Status = "Couldn't check for updates: " + Simplify(ex);
            }
            finally
            {
                IsChecking = false;
            }
        }

        /// <summary>Reads a GitHub "latest release" response. Public for tests.</summary>
        public void ApplyRelease(JObject release)
        {
            LatestTag = (string)release["tag_name"];
            LatestVersion = ParseVersion(LatestTag);
            ReleaseUrl = (string)release["html_url"] ?? ReleasesPage;
            ReleaseNotes = FirstLines((string)release["body"], 6);

            var asset = (release["assets"] as JArray)?.OfType<JObject>()
                .FirstOrDefault(a => string.Equals((string)a["name"], AssetName, StringComparison.OrdinalIgnoreCase));
            DownloadUrl = (string)asset?["browser_download_url"];
            var digest = (string)asset?["digest"]; // "sha256:<hex>", provided by GitHub for release assets
            Sha256 = digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                ? digest.Substring(7).ToLowerInvariant() : null;
        }

        /// <summary>
        /// Downloads and installs the update over the running DLL. Returns a message for the user.
        /// targetDll is normally this plugin's own DLL in SimHub's folder.
        /// </summary>
        public async Task<string> InstallAsync(string targetDll)
        {
            if (!CanInstall) return "There's no update to install.";
            if (IsInstalling) return "Already installing...";
            IsInstalling = true;
            string tmp = targetDll + ".download";
            try
            {
                Status = $"Downloading {LatestTag}...";
                var bytes = await _http.GetByteArrayAsync(DownloadUrl).ConfigureAwait(false);

                if (Sha256 != null)
                {
                    string actual;
                    using (var sha = SHA256.Create())
                        actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                    if (actual != Sha256)
                        return Fail("The download didn't match GitHub's checksum, so it wasn't installed.");
                }

                File.WriteAllBytes(tmp, bytes);

                // Make sure it's really this plugin, at the version the release claims.
                AssemblyName name;
                try { name = AssemblyName.GetAssemblyName(tmp); }
                catch { return Fail("The download isn't a valid plugin file, so it wasn't installed."); }
                if (!string.Equals(name.Name, "RaceFlagRGB", StringComparison.OrdinalIgnoreCase))
                    return Fail("The download isn't the Race Flag RGB plugin, so it wasn't installed.");
                if (Normalize(name.Version) != LatestVersion)
                    return Fail($"The download is version {name.Version.ToString(3)}, not {LatestTag}, so it wasn't installed.");

                string old = targetDll + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(targetDll, old);   // allowed while loaded
                File.Move(tmp, targetDll);
                InstalledPendingRestart = true;
                Status = $"Version {LatestTag} is installed. Restart SimHub to finish.";
                return Status;
            }
            catch (UnauthorizedAccessException)
            {
                return Fail("Windows didn't let the plugin replace its file (SimHub isn't running as administrator). " +
                            "Use Download instead and copy the file in yourself.");
            }
            catch (Exception ex)
            {
                return Fail("The update didn't install: " + Simplify(ex));
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                IsInstalling = false;
            }
        }

        /// <summary>Deletes the previous version left behind by an update. Call at startup.</summary>
        public static void CleanUpAfterUpdate(string dllPath)
        {
            try { var old = dllPath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
        }

        public static Version ParseVersion(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var t = tag.Trim().TrimStart('v', 'V');
            int dash = t.IndexOfAny(new[] { '-', '+' });
            if (dash >= 0) t = t.Substring(0, dash);
            return Version.TryParse(t, out var v) ? Normalize(v) : null;
        }

        /// <summary>Compares as major.minor.build, ignoring the fourth number.</summary>
        public static Version Normalize(Version v) =>
            v == null ? null : new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

        private string Fail(string message)
        {
            Status = message;
            return message;
        }

        private static string FirstLines(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var lines = text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).Take(max);
            return string.Join("\n", lines);
        }

        private static string Simplify(Exception ex)
        {
            while (ex.InnerException != null) ex = ex.InnerException;
            return ex is TaskCanceledException ? "GitHub took too long to answer." : ex.Message;
        }
    }
}
