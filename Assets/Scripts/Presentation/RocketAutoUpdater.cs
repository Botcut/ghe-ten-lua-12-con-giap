using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using TikTokBattleChaos.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace TikTokBattleChaos.Presentation
{
    /// <summary>
    /// In-app Auto-Updater powered by GitHub Releases (Botcut/ghe-ten-lua-12-con-giap):
    /// - Checks latest version asynchronously on startup or on demand.
    /// - Streams the platform build directly to disk with live progress & cancel support.
    /// - Windows PC: extracts ZIP, swaps files cleanly after EXE exits, and auto-relaunches!
    /// - Android: triggers native Android Package Installer via FileProvider (with safe browser fallback).
    /// </summary>
    public sealed class RocketAutoUpdater : MonoBehaviour
    {
        public event Action<RocketReleaseInfo, bool> CheckCompleted; // (info, isManual)
        public event Action<string, bool> CheckFailed;               // (error, isManual)
        public event Action<float, long, long> DownloadProgress;     // (0..1, downloadedBytes, totalBytes)
        public event Action<string> StatusMessage;
        public event Action<bool> BusyChanged;

        public RocketReleaseInfo LatestInfo { get; private set; }
        public bool HasAvailableUpdate => LatestInfo != null && LatestInfo.IsNewer;
        public bool IsChecking { get; private set; }
        public bool IsDownloading { get; private set; }

        private UnityWebRequest _activeDownloadReq;
        private Coroutine _downloadCoroutine;

        public string CurrentVersion => RocketUpdateLogic.CurrentAppVersion;

        public void CheckForUpdates(bool isManual)
        {
            if (IsChecking || IsDownloading) return;
            StartCoroutine(CheckRoutine(isManual));
        }

        public void StartDownloadAndInstall()
        {
            if (IsDownloading || LatestInfo == null) return;
            if (string.IsNullOrEmpty(LatestInfo.DownloadUrl))
            {
                OpenReleasePageFallback();
                return;
            }
            _downloadCoroutine = StartCoroutine(DownloadAndInstallRoutine(LatestInfo));
        }

        public void CancelDownload()
        {
            if (!IsDownloading) return;
            try { _activeDownloadReq?.Abort(); } catch { }
            if (_downloadCoroutine != null)
            {
                StopCoroutine(_downloadCoroutine);
                _downloadCoroutine = null;
            }
            IsDownloading = false;
            BusyChanged?.Invoke(false);
            StatusMessage?.Invoke("Đã hủy tải bản cập nhật.");
        }

        public void OpenReleasePageFallback()
        {
            string url = LatestInfo != null && !string.IsNullOrEmpty(LatestInfo.HtmlUrl)
                ? LatestInfo.HtmlUrl
                : RocketUpdateLogic.ReleasesPageUrl;
            UnityEngine.Application.OpenURL(url);
        }

        private IEnumerator CheckRoutine(bool isManual)
        {
            IsChecking = true;
            BusyChanged?.Invoke(true);
            if (isManual) StatusMessage?.Invoke("Đang kiểm tra phiên bản mới trên GitHub...");

            using (UnityWebRequest req = UnityWebRequest.Get(RocketUpdateLogic.LatestReleaseApiUrl))
            {
                req.timeout = 12;
                req.SetRequestHeader("Accept", "application/vnd.github+json");
                req.SetRequestHeader("User-Agent", "GheTenLua-AutoUpdater/" + CurrentVersion);

                yield return req.SendWebRequest();

                IsChecking = false;
                BusyChanged?.Invoke(false);

                if (req.result != UnityWebRequest.Result.Success)
                {
                    string err = string.IsNullOrEmpty(req.error) ? "Không kết nối được máy chủ cập nhật." : req.error;
                    if (isManual) StatusMessage?.Invoke("Không kiểm tra được cập nhật: " + err);
                    CheckFailed?.Invoke(err, isManual);
                    yield break;
                }

                bool isAndroid = UnityEngine.Application.platform == RuntimePlatform.Android;
                RocketReleaseInfo info = RocketUpdateLogic.ParseGitHubReleaseJson(req.downloadHandler.text, CurrentVersion, isAndroid);
                if (info == null)
                {
                    if (isManual) StatusMessage?.Invoke("Không đọc được thông tin phiên bản.");
                    CheckFailed?.Invoke("Invalid release payload", isManual);
                    yield break;
                }

                LatestInfo = info;
                if (info.IsNewer)
                    StatusMessage?.Invoke($"Có bản mới v{info.NormalizedVersion} ({RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})!");
                else if (isManual)
                    StatusMessage?.Invoke($"Bạn đang dùng bản mới nhất (v{CurrentVersion})!");

                CheckCompleted?.Invoke(info, isManual);
            }
        }

        private IEnumerator DownloadAndInstallRoutine(RocketReleaseInfo info)
        {
            IsDownloading = true;
            BusyChanged?.Invoke(true);

            bool isAndroid = UnityEngine.Application.platform == RuntimePlatform.Android;
            string updatesDir = isAndroid
                ? Path.Combine(UnityEngine.Application.persistentDataPath, "Updates")
                : Path.Combine(UnityEngine.Application.temporaryCachePath, "Updates");

            try { Directory.CreateDirectory(updatesDir); }
            catch (Exception ex)
            {
                FinishDownloadWithError("Không tạo được thư mục tải: " + ex.Message);
                yield break;
            }

            string targetFile = Path.Combine(updatesDir, isAndroid ? "GheTenLua_Update.apk" : "GheTenLua_Update.zip");
            try { if (File.Exists(targetFile)) File.Delete(targetFile); } catch { }

            StatusMessage?.Invoke($"Đang tải bản v{info.NormalizedVersion}...");
            using (UnityWebRequest req = UnityWebRequest.Get(info.DownloadUrl))
            {
                _activeDownloadReq = req;
                req.timeout = 0; // allow slow mobile connections without cutting off large APK/ZIP
                req.SetRequestHeader("User-Agent", "GheTenLua-AutoUpdater/" + CurrentVersion);
                var dh = new DownloadHandlerFile(targetFile) { removeFileOnAbort = true };
                req.downloadHandler = dh;

                UnityWebRequestAsyncOperation op = req.SendWebRequest();
                while (!op.isDone)
                {
                    long total = info.AssetSizeBytes > 0 ? info.AssetSizeBytes : 1;
                    long got = (long)req.downloadedBytes;
                    float pct = info.AssetSizeBytes > 0
                        ? Mathf.Clamp01((float)((double)got / total))
                        : Mathf.Clamp01(req.downloadProgress);
                    DownloadProgress?.Invoke(pct, got, info.AssetSizeBytes);
                    yield return null;
                }

                _activeDownloadReq = null;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    FinishDownloadWithError("Lỗi tải bản cập nhật: " + req.error);
                    yield break;
                }
            }

            if (!File.Exists(targetFile) || new FileInfo(targetFile).Length < 512 * 1024)
            {
                FinishDownloadWithError("File tải về không hợp lệ hoặc bị gián đoạn.");
                yield break;
            }

            // Basic ZIP / APK magic header check ("PK")
            byte[] header = new byte[2];
            using (FileStream fs = File.OpenRead(targetFile))
                fs.Read(header, 0, 2);
            if (header[0] != (byte)'P' || header[1] != (byte)'K')
            {
                FinishDownloadWithError("Gói cập nhật tải về bị lỗi định dạng — hãy thử tải lại.");
                yield break;
            }

            DownloadProgress?.Invoke(1f, info.AssetSizeBytes, info.AssetSizeBytes);
            IsDownloading = false;
            BusyChanged?.Invoke(false);

            if (isAndroid)
            {
                InstallAndroidApk(targetFile, info);
            }
            else if (UnityEngine.Application.platform == RuntimePlatform.WindowsPlayer)
            {
                ApplyWindowsZipUpdateAndRelaunch(targetFile, updatesDir);
            }
            else
            {
                // Running inside Unity Editor or unsupported desktop OS: open folder / release page cleanly!
                StatusMessage?.Invoke($"Đã tải xong gói v{info.NormalizedVersion} tại {targetFile} (chạy trong Editor không tự ghi đè).");
                OpenReleasePageFallback();
            }
        }

        private void FinishDownloadWithError(string message)
        {
            IsDownloading = false;
            _activeDownloadReq = null;
            BusyChanged?.Invoke(false);
            StatusMessage?.Invoke(message);
        }

        private void ApplyWindowsZipUpdateAndRelaunch(string zipPath, string updatesDir)
        {
            try
            {
                // Application.dataPath = "<GameDir>/GheTenLua_Data" -> parent is "<GameDir>" containing GheTenLua.exe
                string gameDir = Directory.GetParent(UnityEngine.Application.dataPath)?.FullName;
                if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                {
                    StatusMessage?.Invoke("Không xác định được thư mục cài đặt game. Đang mở trang tải...");
                    OpenReleasePageFallback();
                    return;
                }

                string exePath = Path.Combine(gameDir, "GheTenLua.exe");
                if (!File.Exists(exePath))
                {
                    string[] exes = Directory.GetFiles(gameDir, "*.exe");
                    if (exes.Length > 0) exePath = exes[0];
                }

                int currentPid = Process.GetCurrentProcess().Id;
                string stageDir = Path.Combine(updatesDir, "Stage_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                string scriptPath = Path.Combine(updatesDir, "gtl_apply_update.ps1");

                string Esc(string p) => (p ?? string.Empty).Replace("'", "''");
                string ps = $@"
$ErrorActionPreference = 'Stop'
$pidToWait = {currentPid}
$zipPath = '{Esc(zipPath)}'
$stageDir = '{Esc(stageDir)}'
$gameDir = '{Esc(gameDir)}'
$exePath = '{Esc(exePath)}'

try {{ Wait-Process -Id $pidToWait -Timeout 20 -ErrorAction SilentlyContinue }} catch {{}}
Start-Sleep -Milliseconds 600

if (Test-Path $stageDir) {{ Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue }}
Expand-Archive -Path $zipPath -DestinationPath $stageDir -Force

$exeFound = Get-ChildItem -Path $stageDir -Filter 'GheTenLua.exe' -Recurse | Select-Object -First 1
$srcRoot = if ($exeFound) {{ $exeFound.Directory.FullName }} else {{ $stageDir }}

Get-ChildItem -Path $srcRoot -Force | ForEach-Object {{
    $dest = Join-Path $gameDir $_.Name
    Copy-Item -Path $_.FullName -Destination $dest -Recurse -Force
}}

Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
if (Test-Path $exePath) {{
    Start-Process -FilePath $exePath -WorkingDirectory $gameDir
}}
";
                File.WriteAllText(scriptPath, ps, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                StatusMessage?.Invoke("Đang cài bản mới và tự khởi động lại game...");
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process.Start(psi);
                UnityEngine.Application.Quit();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[GheTenLua AutoUpdater] Windows self-update failed: " + ex);
                StatusMessage?.Invoke("Không thể tự giải nén (" + ex.Message + "). Đang mở link tải...");
                OpenReleasePageFallback();
            }
        }

        private void InstallAndroidApk(string apkPath, RocketReleaseInfo info)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (AndroidJavaObject fileObj = new AndroidJavaObject("java.io.File", apkPath))
                using (AndroidJavaClass fileProvider = new AndroidJavaClass("androidx.core.content.FileProvider"))
                {
                    string authority = UnityEngine.Application.identifier + ".gtlfileprovider";
                    AndroidJavaObject contentUri = fileProvider.CallStatic<AndroidJavaObject>("getUriForFile", activity, authority, fileObj);

                    using (AndroidJavaClass intentClass = new AndroidJavaClass("android.content.Intent"))
                    using (AndroidJavaObject intent = new AndroidJavaObject("android.content.Intent", intentClass.GetStatic<string>("ACTION_VIEW")))
                    {
                        const int flagGrantRead = 1; // Intent.FLAG_GRANT_READ_URI_PERMISSION
                        const int flagNewTask = 0x10000000; // Intent.FLAG_ACTIVITY_NEW_TASK
                        intent.Call<AndroidJavaObject>("setDataAndType", contentUri, "application/vnd.android.package-archive");
                        intent.Call<AndroidJavaObject>("addFlags", flagGrantRead | flagNewTask);
                        activity.Call("startActivity", intent);
                        StatusMessage?.Invoke($"Đã mở trình cài đặt bản v{info.NormalizedVersion} — bấm Cài đặt / Cập nhật để hoàn tất!");
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[GheTenLua AutoUpdater] Android FileProvider install failed: " + ex);
                StatusMessage?.Invoke("Đang mở link tải APK trực tiếp trong trình duyệt...");
                UnityEngine.Application.OpenURL(info.DownloadUrl);
            }
#else
            StatusMessage?.Invoke("Đã tải APK xong: " + apkPath);
#endif
        }

        private void OnDestroy()
        {
            try { _activeDownloadReq?.Abort(); } catch { }
        }
    }
}
