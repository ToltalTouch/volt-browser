using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Volt;

sealed class UpdateInfo
{
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = "";
    public string LatestVersion { get; set; } = "";
    public string Title { get; set; } = "";
    public string ReleaseNotes { get; set; } = "";
    public string ReleaseUrl { get; set; } = "";
    public string? DownloadUrl { get; set; }
    public string? AssetName { get; set; }
    public string? ExpectedSha256 { get; set; }
}

static class UpdateManager
{
    public const string OfficialRepository = "ToltalTouch/volt-browser";

    public static readonly string[] Repositories =
    [
        OfficialRepository
    ];

    static readonly string[] TrustedAssetHosts =
    [
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    ];

    public static Version CurrentVersion
    {
        get
        {
            var ver = typeof(UpdateManager).Assembly.GetName().Version;
            return ver != null ? new Version(ver.Major, ver.Minor, Math.Max(0, ver.Build)) : new Version(0, 6, 7);
        }
    }

    public static string CurrentVersionString => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!TrustedAssetHosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase)))
            return false;
        if (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
        {
            return uri.AbsolutePath.StartsWith($"/{OfficialRepository}/releases/download/", StringComparison.OrdinalIgnoreCase);
        }
        return true;
    }

    public static bool TryParseSha256(string? raw, out string hex)
    {
        hex = "";
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string trimmed = raw.Trim();
        if (trimmed.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[7..].Trim();
        if (trimmed.Length != 64) return false;
        foreach (char c in trimmed)
        {
            bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!isHex) return false;
        }
        hex = trimmed.ToLowerInvariant();
        return true;
    }

    public static string? ExtractSha256FromChecksums(string checksumContent, string assetName)
    {
        if (string.IsNullOrWhiteSpace(checksumContent) || string.IsNullOrWhiteSpace(assetName)) return null;
        string targetFile = Path.GetFileName(assetName);
        foreach (string rawLine in checksumContent.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 1 && TryParseSha256(parts[0], out string singleHex))
                return singleHex;
            if (parts.Length >= 2 && TryParseSha256(parts[0], out string hex))
            {
                string candidate = Path.GetFileName(parts[^1].TrimStart('*'));
                if (candidate.Equals(targetFile, StringComparison.OrdinalIgnoreCase))
                    return hex;
            }
        }
        return null;
    }

    public static async Task<UpdateInfo> CheckForUpdatesAsync()
    {
        var info = new UpdateInfo
        {
            CurrentVersion = CurrentVersionString
        };

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VOLT-Browser/{CurrentVersionString} (Windows)");

        foreach (var repo in Repositories)
        {
            try
            {
                string apiUrl = $"https://api.github.com/repos/{repo}/releases/latest";
                using var response = await client.GetAsync(apiUrl);
                if (!response.IsSuccessStatusCode) continue;

                string json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (!root.TryGetProperty("tag_name", out var tagElem)) continue;
                string tag = tagElem.GetString() ?? "";
                string cleanTag = tag.TrimStart('v', 'V', ' ');

                if (!Version.TryParse(cleanTag, out var latestVer))
                {
                    // Fallback para versões tipo 0.6.8-beta
                    var parts = cleanTag.Split(new[] { '-', '.', '+' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && int.TryParse(parts[0], out int maj) && int.TryParse(parts[1], out int min))
                    {
                        int bld = parts.Length >= 3 && int.TryParse(parts[2], out int buildNum) ? buildNum : 0;
                        latestVer = new Version(maj, min, bld);
                    }
                }

                if (latestVer == null) continue;

                info.LatestVersion = cleanTag;
                info.Title = root.TryGetProperty("name", out var n) ? (n.GetString() ?? tag) : tag;
                info.ReleaseNotes = root.TryGetProperty("body", out var bodyElem) ? (bodyElem.GetString() ?? "") : "";
                info.ReleaseUrl = $"https://github.com/{repo}/releases/tag/{Uri.EscapeDataString(tag)}";

                if (latestVer > CurrentVersion)
                {
                    info.HasUpdate = true;
                }

                string? checksumAssetUrl = null;
                if (root.TryGetProperty("assets", out var assetsElem) && assetsElem.ValueKind == JsonValueKind.Array)
                {
                    foreach (var asset in assetsElem.EnumerateArray())
                    {
                        string rawName = asset.TryGetProperty("name", out var an) ? (an.GetString() ?? "") : "";
                        string safeName = Path.GetFileName(rawName);
                        string dUrl = asset.TryGetProperty("browser_download_url", out var ad) ? (ad.GetString() ?? "") : "";

                        if (string.IsNullOrEmpty(safeName) || !IsTrustedDownloadUrl(dUrl)) continue;

                        if (info.DownloadUrl is null &&
                            (safeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                             safeName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
                        {
                            info.DownloadUrl = dUrl;
                            info.AssetName = safeName;
                            if (asset.TryGetProperty("digest", out var digestElem) &&
                                TryParseSha256(digestElem.GetString(), out string digestHex))
                            {
                                info.ExpectedSha256 = digestHex;
                            }
                        }
                        else if (safeName.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
                                 safeName.Equals("SHA256SUMS", StringComparison.OrdinalIgnoreCase) ||
                                 safeName.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                        {
                            checksumAssetUrl ??= dUrl;
                        }
                    }
                }

                if (info.DownloadUrl is not null && info.ExpectedSha256 is null && info.AssetName is not null && checksumAssetUrl is not null)
                {
                    try
                    {
                        string checksums = await client.GetStringAsync(checksumAssetUrl);
                        info.ExpectedSha256 = ExtractSha256FromChecksums(checksums, info.AssetName);
                    }
                    catch { }
                }

                return info;
            }
            catch
            {
                // Ignora falha de rede ou rate-limit
            }
        }

        return info;
    }

    public static async Task<string> DownloadUpdateAsync(UpdateInfo info, IProgress<int>? progress = null)
    {
        if (!IsTrustedDownloadUrl(info.DownloadUrl))
        {
            throw new InvalidOperationException("Link de download inválido ou de origem não confiável.");
        }
        if (!TryParseSha256(info.ExpectedSha256, out string expectedHex))
        {
            throw new CryptographicException("A release não fornece hash SHA-256 para verificação de integridade.");
        }

        string updatesFolder = Path.Combine(AppPaths.RootDataDirectory, "Updates");
        Directory.CreateDirectory(updatesFolder);

        string safeName = Path.GetFileName(string.IsNullOrWhiteSpace(info.AssetName) ? "VOLT-Update.exe" : info.AssetName);
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "VOLT-Update.exe";
        string targetFile = Path.Combine(updatesFolder, safeName);
        string tempFile = targetFile + "." + Guid.NewGuid().ToString("N") + ".part";

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"VOLT-Browser/{CurrentVersionString} (Windows)");

        try
        {
            using var response = await client.GetAsync(info.DownloadUrl!, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri is { } finalUri && !IsTrustedDownloadUrl(finalUri.AbsoluteUri))
            {
                throw new InvalidOperationException("Redirecionamento para host não confiável bloqueado.");
            }

            long? totalBytes = response.Content.Headers.ContentLength;
            using var stream = await response.Content.ReadAsStreamAsync();
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using (var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int read;

                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    hasher.AppendData(buffer, 0, read);
                    await fileStream.WriteAsync(buffer.AsMemory(0, read));
                    totalRead += read;
                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int percent = (int)(totalRead * 100 / totalBytes.Value);
                        progress?.Report(percent);
                    }
                }
            }

            byte[] actualBytes = hasher.GetHashAndReset();
            byte[] expectedBytes = Convert.FromHexString(expectedHex);
            if (!CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            {
                throw new CryptographicException("Falha na verificação de integridade (SHA-256) do arquivo baixado.");
            }

            File.Move(tempFile, targetFile, overwrite: true);
            return targetFile;
        }
        catch
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            throw;
        }
    }

    public static void ApplyUpdateAndRestart(string downloadedFilePath)
    {
        if (!File.Exists(downloadedFilePath))
            throw new FileNotFoundException("Arquivo de atualização não encontrado.", downloadedFilePath);

        string currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? Environment.ProcessPath ?? "";

        if (downloadedFilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(downloadedFilePath).Contains("Setup", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = downloadedFilePath,
                UseShellExecute = true
            });
            Environment.Exit(0);
            return;
        }

        if (downloadedFilePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(currentExe))
        {
            // Passa os caminhos por variáveis de ambiente (sem interpolação em script), evitando injeção de comando.
            const string psScript =
                "$src=$env:VOLT_UPDATE_SRC; $dst=$env:VOLT_UPDATE_DST; " +
                "for($i=0; $i -lt 30; $i++){ Start-Sleep -Milliseconds 500; " +
                "try { Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop; break } catch {} }; " +
                "Start-Process -FilePath $dst; " +
                "Remove-Item -LiteralPath $src -Force -ErrorAction SilentlyContinue";

            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-WindowStyle");
            psi.ArgumentList.Add("Hidden");
            psi.ArgumentList.Add("-EncodedCommand");
            psi.ArgumentList.Add(encoded);
            psi.Environment["VOLT_UPDATE_SRC"] = downloadedFilePath;
            psi.Environment["VOLT_UPDATE_DST"] = currentExe;

            Process.Start(psi);
            Environment.Exit(0);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = downloadedFilePath,
            UseShellExecute = true
        });
    }
}
