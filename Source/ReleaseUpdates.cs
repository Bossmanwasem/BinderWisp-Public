using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

internal static class ReleaseUpdates
{
    public sealed class Asset { public string name, digest, browser_download_url; public long size; }
    public sealed class Release { public string tag_name; public Asset[] assets; }

    public static async void Check(Window owner)
    {
        try
        {
            const string repo = "Bossmanwasem/BinderWisp-Public";
            using (var client = new WebClient())
            {
                client.Headers["User-Agent"] = "BinderWisp-Public";
                string json = await client.DownloadStringTaskAsync("https://api.github.com/repos/" + repo + "/releases/latest");
                var release = new JavaScriptSerializer().Deserialize<Release>(json);
                Version latest;
                if (release.tag_name == null || !release.tag_name.StartsWith("v") ||
                    !Version.TryParse(release.tag_name.Substring(1), out latest) ||
                    latest <= Assembly.GetExecutingAssembly().GetName().Version) return;
                string url = "https://github.com/" + repo + "/releases/download/" + release.tag_name + "/BinderWispSetup.exe";
                var asset = Array.Find(release.assets, a => a.name == "BinderWispSetup.exe" && a.browser_download_url == url);
                if (asset == null || asset.digest == null || asset.size <= 0 || asset.size > 100000000) return;
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BinderWisp Public", "Updates");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "BinderWispSetup-" + latest + ".exe");
                if (!Valid(path, asset))
                {
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        await client.DownloadFileTaskAsync(new Uri(url), temp);
                        if (!Valid(temp, asset)) return;
                        if (File.Exists(path)) File.Replace(temp, path, null);
                        else File.Move(temp, path);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                if (owner.IsVisible && MessageBox.Show(owner, "Version " + latest + " is ready. Open the installer now?", "BinderWisp update", MessageBoxButton.YesNo) == MessageBoxResult.Yes && Valid(path, asset))
                    Process.Start(path);
            }
        }
        catch (Exception error) { Trace.WriteLine("Update check: " + error.Message); }
    }

    private static bool Valid(string path, Asset asset)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != asset.size) return false;
        using (var stream = File.OpenRead(path))
        using (var hash = SHA256.Create())
            return String.Equals("sha256:" + BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""), asset.digest, StringComparison.OrdinalIgnoreCase);
    }
}
