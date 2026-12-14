using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lunaris
{
    internal sealed class ReleaseInfo
    {
        internal readonly string Version;
        internal readonly string Url;
        internal readonly ReleasePackage Package;

        internal ReleaseInfo(string version, string url, ReleasePackage package)
        {
            Version = version;
            Url = url;
            Package = package;
        }
    }

    internal sealed class ReleasePackage
    {
        internal readonly string Name, Url, Digest;
        internal readonly int Size;
        internal ReleasePackage(string tag, string name, int size, string digest)
        {
            Name = name;
            Url = ReleaseUpdates.ProjectUrl + "/releases/download/" + tag + "/" + name;
            Size = size;
            Digest = digest;
        }
    }

    internal sealed class ReleaseUpdates : IDisposable
    {
        internal const string ProjectUrl = "https://github.com/Dosash/lunaris-dock";
        private const string LatestUrl = "https://api.github.com/repos/Dosash/lunaris-dock/releases/latest";
        private static readonly Version Installed = typeof(ReleaseUpdates).Assembly.GetName().Version;
        internal static readonly string CurrentVersion = DisplayVersion(Installed);
        private readonly HttpClient client;

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name="tag_name", IsRequired=true)] public string Tag { get; set; }
            [DataMember(Name="draft", IsRequired=true)] public bool Draft { get; set; }
            [DataMember(Name="prerelease", IsRequired=true)] public bool Prerelease { get; set; }
            [DataMember(Name="assets")] public Asset[] Assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember(Name="name")] public string Name { get; set; }
            [DataMember(Name="state")] public string State { get; set; }
            [DataMember(Name="size")] public long Size { get; set; }
            [DataMember(Name="digest")] public string Digest { get; set; }
        }

        internal ReleaseUpdates() : this(new HttpClientHandler { AllowAutoRedirect = false }) { }

        internal ReleaseUpdates(HttpMessageHandler handler)
        {
            client = new HttpClient(handler) {
                Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 4 * 1024 * 1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LunarisDock/" + CurrentVersion);
        }

        private static string DisplayVersion(Version version)
        {
            return version.ToString(version.Revision > 0 ? 4 : 3);
        }

        private static Version WithRevision(Version version)
        {
            return version.Revision >= 0 ? version : new Version(version.Major, version.Minor, Math.Max(0, version.Build), 0);
        }

        internal async Task<ReleaseInfo> LatestAsync(CancellationToken token)
        {
            using (var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl))
            {
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotFound) return null;
                    response.EnsureSuccessStatusCode();
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        return ReadRelease(stream, Installed);
                }
            }
        }

        internal static ReleaseInfo ReadRelease(Stream stream, Version installed)
        {
            return ParseRelease(stream, installed, SettingsStore.Portable);
        }

        internal static ReleaseInfo ParseRelease(Stream stream, Version installed, bool portable)
        {
            var serializer = new DataContractJsonSerializer(typeof(Release));
            var release = (Release)serializer.ReadObject(stream);
            if (release == null || release.Draft || release.Prerelease || String.IsNullOrEmpty(release.Tag)) return null;
            string tag = release.Tag;
            string number = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
            Version parsed;
            if (!Version.TryParse(number, out parsed) || parsed.Build < 0 || parsed.ToString() != number) return null;
            var version = WithRevision(parsed);
            if (version <= WithRevision(installed)) return null;
            string name = "LunarisDock-" + number + "-x64-" + (portable ? "Portable.zip" : "Setup.exe");
            Asset file = null, checksum = null;
            foreach (var asset in release.Assets ?? new Asset[0])
            {
                if (asset == null || asset.State != "uploaded") continue;
                if (asset.Name == name) file = asset;
                if (asset.Name == name + ".sha256") checksum = asset;
            }
            ReleasePackage package = null;
            if (file != null && file.Size > 0 && file.Size <= 32 * 1024 * 1024 &&
                checksum != null && checksum.Size > 0 && checksum.Size <= 512)
                package = new ReleasePackage(tag, name, (int)file.Size, file.Digest);
            return new ReleaseInfo(DisplayVersion(version), ProjectUrl + "/releases/tag/" + tag, package);
        }

        internal static string Hash(Stream stream)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal async Task<byte[]> DownloadAsync(ReleasePackage package, IProgress<int> progress, CancellationToken token)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                var record = await ReadAsset(package.Url + ".sha256", 512, null, timeout.Token).ConfigureAwait(false);
                var bytes = await ReadAsset(package.Url, package.Size, progress, timeout.Token).ConfigureAwait(false);
                string hash;
                using (var stream = new MemoryStream(bytes)) hash = Hash(stream);
                if (bytes.Length != package.Size ||
                    Encoding.ASCII.GetString(record).TrimEnd('\r', '\n') != hash + "  " + package.Name ||
                    (!String.IsNullOrEmpty(package.Digest) && package.Digest != "sha256:" + hash))
                    throw new InvalidDataException();
                return bytes;
            }
        }

        // Never follow a URL supplied in release JSON. GitHub redirects the canonical
        // project download to a short-lived URL on its asset host.
        private async Task<byte[]> ReadAsset(string url, int limit, IProgress<int> progress, CancellationToken token)
        {
            var uri = new Uri(url);
            for (int attempt = 0; attempt < 4; attempt++)
            using (var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
            {
                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                {
                    uri = response.Headers.Location;
                    if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != "https" || !uri.IsDefaultPort ||
                        uri.UserInfo != "" || (uri.Host != "release-assets.githubusercontent.com" &&
                        uri.Host != "objects.githubusercontent.com" && uri.Host != "github-releases.githubusercontent.com"))
                        throw new InvalidDataException();
                    continue;
                }
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
                using (token.Register(response.Dispose))
                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new MemoryStream(limit))
                {
                    var buffer = new byte[65536];
                    int count, percent = 0;
                    while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) != 0)
                    {
                        if (output.Length + count > limit) throw new InvalidDataException();
                        output.Write(buffer, 0, count);
                        int value = (int)(100 * output.Length / limit);
                        if (progress != null && value != percent) progress.Report(percent = value);
                    }
                    return output.ToArray();
                }
            }
            throw new InvalidDataException();
        }

        public void Dispose() { client.Dispose(); }
    }
}
