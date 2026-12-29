using System;
using UnityEngine;

namespace TikTokBattleChaos.Core
{
    /// <summary>
    /// Parsed GitHub Release metadata for "Ghế Tên Lửa — 12 Con Giáp" auto-updater.
    /// </summary>
    [Serializable]
    public sealed class RocketReleaseInfo
    {
        public string TagName = string.Empty;
        public string NormalizedVersion = string.Empty;
        public string Title = string.Empty;
        public string ReleaseNotes = string.Empty;
        public string HtmlUrl = string.Empty;
        public string DownloadUrl = string.Empty;
        public string AssetName = string.Empty;
        public long AssetSizeBytes;
        public string PatchDownloadUrl = string.Empty;
        public string PatchAssetName = string.Empty;
        public long PatchSizeBytes;
        public bool IsNewer;

        public bool HasSmartPatch => !string.IsNullOrEmpty(PatchDownloadUrl) && PatchSizeBytes > 0 &&
            (AssetSizeBytes <= 0 || PatchSizeBytes < AssetSizeBytes);
        public long EffectiveDownloadBytes => HasSmartPatch ? PatchSizeBytes : AssetSizeBytes;
        public int SavedPercent => (HasSmartPatch && AssetSizeBytes > 0)
            ? Mathf.Clamp(Mathf.RoundToInt((1f - (float)PatchSizeBytes / AssetSizeBytes) * 100f), 1, 99)
            : 0;
    }

    /// <summary>
    /// Pure, unit-testable SemVer comparison and GitHub Releases API JSON parser.
    /// Single source of truth for CurrentAppVersion across PC EXE, Android APK, and GitHub Releases.
    /// </summary>
    public static class RocketUpdateLogic
    {
        public const string CurrentAppVersion = "2.5.1";
        public const int CurrentAndroidVersionCode = 251;
        public const string GitHubOwner = "Botcut";
        public const string GitHubRepo = "ghe-ten-lua-12-con-giap";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";
        public const string ReleasesPageUrl = "https://github.com/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest";

        [Serializable]
        private sealed class GhReleaseDto
        {
            public string tag_name;
            public string name;
            public string body;
            public string html_url;
            public bool draft;
            public bool prerelease;
            public GhAssetDto[] assets;
        }

        [Serializable]
        private sealed class GhAssetDto
        {
            public string name;
            public string browser_download_url;
            public long size;
        }

        public static string NormalizeVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "0.0.0";
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash >= 0) s = s.Substring(0, dash);
            return s.Trim();
        }

        /// <summary>
        /// Compares two semantic version strings (e.g. "v2.10.0" vs "2.9.0").
        /// Returns > 0 if a > b, 0 if equal, < 0 if a < b.
        /// </summary>
        public static int CompareSemVer(string a, string b)
        {
            int[] pa = ParseParts(a);
            int[] pb = ParseParts(b);
            for (int i = 0; i < 3; i++)
            {
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            }
            return 0;
        }

        private static int[] ParseParts(string raw)
        {
            int[] res = { 0, 0, 0 };
            string norm = NormalizeVersion(raw);
            string[] split = norm.Split('.');
            for (int i = 0; i < Math.Min(3, split.Length); i++)
            {
                if (int.TryParse(split[i], out int val))
                    res[i] = Math.Max(0, val);
            }
            return res;
        }

        public static RocketReleaseInfo ParseGitHubReleaseJson(string json, string currentVersion, bool isAndroid)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            GhReleaseDto dto = JsonUtility.FromJson<GhReleaseDto>(json);
            if (dto == null || string.IsNullOrWhiteSpace(dto.tag_name)) return null;

            string normRemote = NormalizeVersion(dto.tag_name);
            var info = new RocketReleaseInfo
            {
                TagName = dto.tag_name.Trim(),
                NormalizedVersion = normRemote,
                Title = string.IsNullOrWhiteSpace(dto.name) ? dto.tag_name.Trim() : dto.name.Trim(),
                ReleaseNotes = CleanReleaseNotes(dto.body),
                HtmlUrl = string.IsNullOrWhiteSpace(dto.html_url) ? ReleasesPageUrl : dto.html_url.Trim(),
                IsNewer = !dto.draft && CompareSemVer(normRemote, currentVersion) > 0
            };

            if (dto.assets != null && dto.assets.Length > 0)
            {
                GhAssetDto picked = PickPlatformAsset(dto.assets, isAndroid);
                if (picked != null)
                {
                    info.AssetName = picked.name ?? string.Empty;
                    info.DownloadUrl = picked.browser_download_url ?? string.Empty;
                    info.AssetSizeBytes = picked.size;
                }

                GhAssetDto patch = PickSmartPatchAsset(dto.assets, currentVersion, normRemote, isAndroid);
                if (patch != null)
                {
                    info.PatchAssetName = patch.name ?? string.Empty;
                    info.PatchDownloadUrl = patch.browser_download_url ?? string.Empty;
                    info.PatchSizeBytes = patch.size;
                }
            }

            return info;
        }

        private static GhAssetDto PickPlatformAsset(GhAssetDto[] assets, bool isAndroid)
        {
            string wantedExt = isAndroid ? ".apk" : ".zip";
            foreach (GhAssetDto a in assets)
            {
                if (a == null || string.IsNullOrEmpty(a.name) || string.IsNullOrEmpty(a.browser_download_url)) continue;
                // Skip smart patch packages when selecting the Full fallback build!
                if (a.name.IndexOf("Patch", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (a.name.EndsWith(wantedExt, StringComparison.OrdinalIgnoreCase))
                    return a;
            }
            return null;
        }

        private static GhAssetDto PickSmartPatchAsset(GhAssetDto[] assets, string currentVersion, string targetVersion, bool isAndroid)
        {
            string curNorm = NormalizeVersion(currentVersion);
            string tgtNorm = NormalizeVersion(targetVersion);
            string wantedExt = isAndroid ? ".rpatch" : ".zip";
            string platformHint = isAndroid ? "Mobile" : "Windows";
            string fromTagA = $"from_v{curNorm}_to_v{tgtNorm}";
            string fromTagB = $"from_{curNorm}_to_{tgtNorm}";

            foreach (GhAssetDto a in assets)
            {
                if (a == null || string.IsNullOrEmpty(a.name) || string.IsNullOrEmpty(a.browser_download_url)) continue;
                if (a.name.IndexOf("Patch", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!a.name.EndsWith(wantedExt, StringComparison.OrdinalIgnoreCase)) continue;
                if (a.name.IndexOf(platformHint, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (a.name.IndexOf(fromTagA, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    a.name.IndexOf(fromTagB, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return a;
                }
            }
            return null;
        }

        public static string CleanReleaseNotes(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "• Cải tiến hiệu năng, sửa lỗi và đồng bộ tính năng mới nhất.";
            string s = raw.Replace("\r\n", "\n").Replace("\r", "\n").Replace("## ", "").Replace("### ", "").Replace("**", "").Trim();
            return s.Length > 700 ? s.Substring(0, 700).TrimEnd() + "..." : s;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "";
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 1.0) return $"{mb:F1} MB";
            return $"{bytes / 1024.0:F0} KB";
        }
    }
}
