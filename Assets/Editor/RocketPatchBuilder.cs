using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using TikTokBattleChaos.Core;
using UnityEditor;
using UnityEngine;

namespace TikTokBattleChaos.Editor
{
    /// <summary>
    /// Generates verified Smart Delta Patches for BOTH platforms during release packaging:
    /// - Windows PC: File-level SHA-256 diff ZIP (only changed/added files + _patch_delete.txt) -> ~98-99% smaller!
    /// - Android Mobile: Byte-exact RPATCH01 binary delta (.rpatch) verified by full SHA-256 round-trip reconstruction!
    /// </summary>
    public static class RocketPatchBuilder
    {
        /// <summary>
        /// Batchmode CLI entry point:
        /// -oldWinZip <path> -newWinZip <path> -outWinPatch <path>
        /// -oldApk <path> -newApk <path> -outApkPatch <path>
        /// </summary>
        public static void BuildReleasePatchesFromArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            string GetArg(string key)
            {
                for (int i = 0; i < args.Length - 1; i++)
                    if (args[i] == key) return args[i + 1];
                return string.Empty;
            }

            string oldWin = GetArg("-oldWinZip");
            string newWin = GetArg("-newWinZip");
            string outWin = GetArg("-outWinPatch");
            if (!string.IsNullOrEmpty(oldWin) && !string.IsNullOrEmpty(newWin) && !string.IsNullOrEmpty(outWin))
            {
                long bytes = BuildWindowsPatchZip(oldWin, newWin, outWin, out int changed, out int deleted);
                Debug.Log($"[RocketPatchBuilder] Windows Patch READY: {outWin} | Size={bytes / (1024.0 * 1024.0):F2} MB | Changed={changed} | Deleted={deleted}");
            }

            string oldApk = GetArg("-oldApk");
            string newApk = GetArg("-newApk");
            string outApk = GetArg("-outApkPatch");
            if (!string.IsNullOrEmpty(oldApk) && !string.IsNullOrEmpty(newApk) && !string.IsNullOrEmpty(outApk))
            {
                long bytes = BuildAndVerifyAndroidDeltaPatch(oldApk, newApk, outApk);
                Debug.Log($"[RocketPatchBuilder] Android Delta Patch VERIFIED: {outApk} | Size={bytes / (1024.0 * 1024.0):F2} MB");
            }
        }

        public static long BuildWindowsPatchZip(string oldZipPath, string newZipPath, string patchZipOutPath, out int changedCount, out int deletedCount)
        {
            if (!File.Exists(oldZipPath)) throw new FileNotFoundException("Old Windows ZIP not found", oldZipPath);
            if (!File.Exists(newZipPath)) throw new FileNotFoundException("New Windows ZIP not found", newZipPath);

            var oldHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (ZipArchive oldZip = ZipFile.OpenRead(oldZipPath))
            {
                string oldPrefix = DetectCommonRootPrefix(oldZip);
                foreach (ZipArchiveEntry e in oldZip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue; // directory entry
                    string rel = StripPrefix(e.FullName, oldPrefix);
                    oldHashes[rel] = ComputeEntrySha256(e);
                }
            }

            string outDir = Path.GetDirectoryName(patchZipOutPath);
            if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            if (File.Exists(patchZipOutPath)) File.Delete(patchZipOutPath);

            changedCount = 0;
            var newKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            using (ZipArchive newZip = ZipFile.OpenRead(newZipPath))
            using (ZipArchive patchZip = ZipFile.Open(patchZipOutPath, ZipArchiveMode.Create))
            {
                string newPrefix = DetectCommonRootPrefix(newZip);
                foreach (ZipArchiveEntry e in newZip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue;
                    string rel = StripPrefix(e.FullName, newPrefix);
                    newKeys.Add(rel);
                    string newHash = ComputeEntrySha256(e);
                    if (!oldHashes.TryGetValue(rel, out string oldHash) || oldHash != newHash)
                    {
                        ZipArchiveEntry dst = patchZip.CreateEntry(rel, System.IO.Compression.CompressionLevel.Optimal);
                        using (Stream srcStream = e.Open())
                        using (Stream dstStream = dst.Open())
                            srcStream.CopyTo(dstStream);
                        changedCount++;
                    }
                }

                var deleted = new List<string>();
                foreach (string oldRel in oldHashes.Keys)
                {
                    if (!newKeys.Contains(oldRel)) deleted.Add(oldRel);
                }
                deletedCount = deleted.Count;
                if (deleted.Count > 0)
                {
                    ZipArchiveEntry delEntry = patchZip.CreateEntry("_patch_delete.txt", System.IO.Compression.CompressionLevel.Optimal);
                    using (var sw = new StreamWriter(delEntry.Open(), new UTF8Encoding(false)))
                    {
                        foreach (string d in deleted) sw.WriteLine(d.Replace('/', '\\'));
                    }
                }
            }

            return new FileInfo(patchZipOutPath).Length;
        }

        public static long BuildAndVerifyAndroidDeltaPatch(string oldApkPath, string newApkPath, string patchOutPath)
        {
            long patchBytes = RocketDeltaPatcher.CreatePatch(oldApkPath, newApkPath, patchOutPath);

            // Mandatory round-trip SHA-256 verification before shipping!
            string verifyApk = patchOutPath + ".verify_tmp.apk";
            try
            {
                bool ok = RocketDeltaPatcher.ApplyPatch(oldApkPath, patchOutPath, verifyApk, out string err);
                if (!ok) throw new InvalidOperationException("Android delta patch round-trip failed: " + err);
                string expectedSha = RocketDeltaPatcher.ComputeFileSha256Hex(newApkPath);
                string actualSha = RocketDeltaPatcher.ComputeFileSha256Hex(verifyApk);
                if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"SHA-256 mismatch! expected={expectedSha} actual={actualSha}");
            }
            finally
            {
                try { if (File.Exists(verifyApk)) File.Delete(verifyApk); } catch { }
            }

            return patchBytes;
        }

        private static string DetectCommonRootPrefix(ZipArchive zip)
        {
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                if (e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    !e.Name.StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase))
                {
                    string norm = e.FullName.Replace('\\', '/');
                    int slash = norm.LastIndexOf('/');
                    return slash >= 0 ? norm.Substring(0, slash + 1) : string.Empty;
                }
            }
            return string.Empty;
        }

        private static string StripPrefix(string fullName, string prefix)
        {
            string norm = fullName.Replace('\\', '/');
            if (!string.IsNullOrEmpty(prefix) && norm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                norm = norm.Substring(prefix.Length);
            return norm.TrimStart('/');
        }

        private static string ComputeEntrySha256(ZipArchiveEntry entry)
        {
            using (var sha = SHA256.Create())
            using (Stream s = entry.Open())
            {
                byte[] h = sha.ComputeHash(s);
                var sb = new StringBuilder(64);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
