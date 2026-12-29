using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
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
        private string _pendingAndroidInstallApkPath = string.Empty;
        private RocketReleaseInfo _pendingAndroidInstallInfo;

        public string CurrentVersion => RocketUpdateLogic.CurrentAppVersion;

        public void CheckForUpdates(bool isManual)
        {
            if (IsChecking || IsDownloading) return;
            StartCoroutine(CheckRoutine(isManual));
        }

        public void StartDownloadAndInstall()
        {
            if (IsDownloading || LatestInfo == null) return;
            if (string.IsNullOrEmpty(LatestInfo.DownloadUrl) && string.IsNullOrEmpty(LatestInfo.PatchDownloadUrl))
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
                {
                    if (info.HasSmartPatch)
                        StatusMessage?.Invoke($"Có bản mới v{info.NormalizedVersion}! Bản vá nhẹ chỉ {RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)} (tiết kiệm {info.SavedPercent}%)!");
                    else
                        StatusMessage?.Invoke($"Có bản mới v{info.NormalizedVersion} ({RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})!");
                }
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

            string androidBaseApk = isAndroid ? GetAndroidInstalledApkPath() : string.Empty;
            bool trySmartPatch = info.HasSmartPatch && (!isAndroid || !string.IsNullOrEmpty(androidBaseApk));

            if (trySmartPatch)
            {
                string patchFile = Path.Combine(updatesDir, isAndroid ? "GheTenLua_Update.rpatch" : "GheTenLua_Patch.zip");
                StatusMessage?.Invoke($"⚡ Đang tải bản vá nhẹ v{info.NormalizedVersion} ({RocketUpdateLogic.FormatBytes(info.PatchSizeBytes)}, tiết kiệm {info.SavedPercent}%)...");

                bool dlOk = false;
                string dlErr = string.Empty;
                yield return DownloadFileToDiskRoutine(info.PatchDownloadUrl, patchFile, info.PatchSizeBytes,
                    (ok, err) => { dlOk = ok; dlErr = err; });

                if (dlOk)
                {
                    if (isAndroid)
                    {
                        if (RocketDeltaPatcher.IsValidPatchHeader(patchFile))
                        {
                            string targetApk = Path.Combine(updatesDir, "GheTenLua_Update.apk");
                            StatusMessage?.Invoke("Đang ghép bản vá thông minh vào APK (kiểm tra SHA-256)...");
                            float applyProgress = 0f;
                            string applyErr = string.Empty;
                            var applyTask = Task.Run(() =>
                            {
                                bool ok = RocketDeltaPatcher.ApplyPatch(androidBaseApk, patchFile, targetApk, out string err,
                                    p => applyProgress = p);
                                applyErr = err;
                                return ok;
                            });
                            while (!applyTask.IsCompleted)
                            {
                                DownloadProgress?.Invoke(Mathf.Clamp01(applyProgress), 0, 0);
                                yield return null;
                            }
                            try { if (File.Exists(patchFile)) File.Delete(patchFile); } catch { }

                            if (!applyTask.IsFaulted && applyTask.Result && File.Exists(targetApk))
                            {
                                DownloadProgress?.Invoke(1f, info.PatchSizeBytes, info.PatchSizeBytes);
                                IsDownloading = false;
                                BusyChanged?.Invoke(false);
                                InstallAndroidApk(targetApk, info);
                                yield break;
                            }
                            UnityEngine.Debug.LogWarning("[GheTenLua AutoUpdater] Android delta patch fallback -> Full APK: " + applyErr);
                        }
                        else
                        {
                            try { if (File.Exists(patchFile)) File.Delete(patchFile); } catch { }
                        }
                    }
                    else if (HasZipMagicHeader(patchFile))
                    {
                        DownloadProgress?.Invoke(1f, info.PatchSizeBytes, info.PatchSizeBytes);
                        IsDownloading = false;
                        BusyChanged?.Invoke(false);
                        if (UnityEngine.Application.platform == RuntimePlatform.WindowsPlayer)
                        {
                            ApplyWindowsZipUpdateAndRelaunch(patchFile, updatesDir, isPatchOverlay: true);
                        }
                        else
                        {
                            StatusMessage?.Invoke($"Đã tải xong bản vá v{info.NormalizedVersion} tại {patchFile} (chạy trong Editor không tự ghi đè).");
                            OpenReleasePageFallback();
                        }
                        yield break;
                    }
                }

                // Seamless automatic fallback to Full package if patch was incompatible or unavailable!
                if (string.IsNullOrEmpty(info.DownloadUrl))
                {
                    FinishDownloadWithError(string.IsNullOrEmpty(dlErr) ? "Không thể áp dụng bản vá." : dlErr);
                    yield break;
                }
                StatusMessage?.Invoke("Đang chuyển sang tải gói đầy đủ để đảm bảo an toàn...");
            }

            // Full build download path (first-time update from older versions or fallback)
            if (string.IsNullOrEmpty(info.DownloadUrl))
            {
                FinishDownloadWithError("Không tìm thấy đường dẫn tải bản cập nhật.");
                yield break;
            }

            string targetFile = Path.Combine(updatesDir, isAndroid ? "GheTenLua_Update.apk" : "GheTenLua_Update.zip");
            StatusMessage?.Invoke($"Đang tải bản đầy đủ v{info.NormalizedVersion} ({RocketUpdateLogic.FormatBytes(info.AssetSizeBytes)})...");

            bool fullOk = false;
            string fullErr = string.Empty;
            yield return DownloadFileToDiskRoutine(info.DownloadUrl, targetFile, info.AssetSizeBytes,
                (ok, err) => { fullOk = ok; fullErr = err; });
            if (!fullOk)
            {
                FinishDownloadWithError(fullErr);
                yield break;
            }

            if (!File.Exists(targetFile) || new FileInfo(targetFile).Length < 512 * 1024 || !HasZipMagicHeader(targetFile))
            {
                FinishDownloadWithError("Gói cập nhật tải về không hợp lệ hoặc bị gián đoạn — hãy thử tải lại.");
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
                ApplyWindowsZipUpdateAndRelaunch(targetFile, updatesDir, isPatchOverlay: false);
            }
            else
            {
                // Running inside Unity Editor or unsupported desktop OS: open folder / release page cleanly!
                StatusMessage?.Invoke($"Đã tải xong gói v{info.NormalizedVersion} tại {targetFile} (chạy trong Editor không tự ghi đè).");
                OpenReleasePageFallback();
            }
        }

        private IEnumerator DownloadFileToDiskRoutine(string url, string targetFile, long expectedBytes, Action<bool, string> done)
        {
            try { if (File.Exists(targetFile)) File.Delete(targetFile); } catch { }

            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                _activeDownloadReq = req;
                req.timeout = 0; // allow slow mobile connections without cutting off large APK/ZIP
                req.SetRequestHeader("User-Agent", "GheTenLua-AutoUpdater/" + CurrentVersion);
                var dh = new DownloadHandlerFile(targetFile) { removeFileOnAbort = true };
                req.downloadHandler = dh;

                UnityWebRequestAsyncOperation op = req.SendWebRequest();
                while (!op.isDone)
                {
                    long total = expectedBytes > 0 ? expectedBytes : 1;
                    long got = (long)req.downloadedBytes;
                    float pct = expectedBytes > 0
                        ? Mathf.Clamp01((float)((double)got / total))
                        : Mathf.Clamp01(req.downloadProgress);
                    DownloadProgress?.Invoke(pct, got, expectedBytes);
                    yield return null;
                }

                _activeDownloadReq = null;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    done?.Invoke(false, "Lỗi tải bản cập nhật: " + req.error);
                    yield break;
                }
            }

            done?.Invoke(File.Exists(targetFile) && new FileInfo(targetFile).Length > 0, string.Empty);
        }

        private static bool HasZipMagicHeader(string filePath)
        {
            try
            {
                if (!File.Exists(filePath) || new FileInfo(filePath).Length < 4) return false;
                byte[] header = new byte[2];
                using (FileStream fs = File.OpenRead(filePath))
                    fs.Read(header, 0, 2);
                return header[0] == (byte)'P' && header[1] == (byte)'K';
            }
            catch { return false; }
        }

        private static string GetAndroidInstalledApkPath()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var appInfo = activity?.Call<AndroidJavaObject>("getApplicationInfo"))
                {
                    string src = appInfo?.Get<string>("sourceDir");
                    if (!string.IsNullOrEmpty(src) && File.Exists(src)) return src;
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[GheTenLua AutoUpdater] Could not read installed APK sourceDir: " + ex.Message);
            }
#endif
            return string.Empty;
        }

        private void FinishDownloadWithError(string message)
        {
            IsDownloading = false;
            _activeDownloadReq = null;
            BusyChanged?.Invoke(false);
            StatusMessage?.Invoke(message);
        }

        private void ApplyWindowsZipUpdateAndRelaunch(string zipPath, string updatesDir, bool isPatchOverlay)
        {
            try
            {
                // Application.dataPath = "<GameDir>/GheTenLua_Data" -> parent is "<GameDir>" containing game EXE
                string gameDir = Directory.GetParent(UnityEngine.Application.dataPath)?.FullName;
                if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                {
                    StatusMessage?.Invoke("Không xác định được thư mục cài đặt game. Đang mở trang tải...");
                    OpenReleasePageFallback();
                    return;
                }

                string exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                {
                    exePath = Path.Combine(gameDir, "GheTenLua.exe");
                    if (!File.Exists(exePath))
                    {
                        foreach (string cand in Directory.GetFiles(gameDir, "*.exe"))
                        {
                            if (!Path.GetFileName(cand).StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase))
                            {
                                exePath = cand;
                                break;
                            }
                        }
                    }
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
$isPatch = {(isPatchOverlay ? "$true" : "$false")}

try {{ Wait-Process -Id $pidToWait -Timeout 20 -ErrorAction SilentlyContinue }} catch {{}}
Start-Sleep -Milliseconds 600

if (Test-Path $stageDir) {{ Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue }}
Expand-Archive -Path $zipPath -DestinationPath $stageDir -Force

$srcRoot = $stageDir
if (-not $isPatch) {{
    $exeFound = Get-ChildItem -Path $stageDir -Filter '*.exe' -Recurse | Where-Object {{ $_.Name -notlike 'UnityCrashHandler*' }} | Select-Object -First 1
    if ($exeFound) {{ $srcRoot = $exeFound.Directory.FullName }}
}}

$delList = Join-Path $srcRoot '_patch_delete.txt'
if (Test-Path $delList) {{
    $fullGame = [System.IO.Path]::GetFullPath($gameDir)
    Get-Content -Path $delList -Encoding UTF8 | ForEach-Object {{
        $rel = $_.Trim()
        if ($rel -and (-not $rel.Contains('..'))) {{
            $target = [System.IO.Path]::GetFullPath((Join-Path $fullGame $rel))
            if ($target.StartsWith($fullGame, [System.StringComparison]::OrdinalIgnoreCase) -and (Test-Path $target)) {{
                Remove-Item -Path $target -Force -ErrorAction SilentlyContinue
            }}
        }}
    }}
}}

# Copy EVERY file cleanly into its exact relative path (fixes PowerShell 5.1 Copy-Item nested-folder bug!)
Get-ChildItem -Path $srcRoot -File -Recurse -Force | Where-Object {{ $_.Name -ne '_patch_delete.txt' }} | ForEach-Object {{
    $relPath = $_.FullName.Substring($srcRoot.Length).TrimStart('\','/')
    $destFile = Join-Path $gameDir $relPath
    $destDir = Split-Path -Parent $destFile
    if (-not (Test-Path $destDir)) {{ New-Item -ItemType Directory -Path $destDir -Force | Out-Null }}
    for ($retry = 0; $retry -lt 8; $retry++) {{
        try {{
            Copy-Item -LiteralPath $_.FullName -Destination $destFile -Force
            break
        }} catch {{
            Start-Sleep -Milliseconds 350
        }}
    }}
}}

# Clean up any leftover nested GheTenLua_Data\GheTenLua_Data from earlier builds
$nestedLegacy = Join-Path $gameDir 'GheTenLua_Data\GheTenLua_Data'
if (Test-Path $nestedLegacy) {{ Remove-Item -LiteralPath $nestedLegacy -Recurse -Force -ErrorAction SilentlyContinue }}

Remove-Item $stageDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $zipPath -Force -ErrorAction SilentlyContinue
if (Test-Path $exePath) {{
    Start-Process -FilePath $exePath -WorkingDirectory $gameDir
}}
";
                File.WriteAllText(scriptPath, ps, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                StatusMessage?.Invoke(isPatchOverlay
                    ? "⚡ Đang vá file thay đổi và tự khởi động lại game..."
                    : "Đang cài bản mới và tự khởi động lại game...");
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
                {
                    // Android 8.0+ (API 26+): check "Install unknown apps" permission BEFORE launching installer!
                    // Without this, Android silently blocks in-app APK installation!
                    int sdkInt = 0;
                    try
                    {
                        using (var ver = new AndroidJavaClass("android.os.Build$VERSION"))
                            sdkInt = ver.GetStatic<int>("SDK_INT");
                    }
                    catch { }

                    if (sdkInt >= 26)
                    {
                        using (AndroidJavaObject pm = activity.Call<AndroidJavaObject>("getPackageManager"))
                        {
                            bool canInstall = pm != null && pm.Call<bool>("canRequestPackageInstalls");
                            if (!canInstall)
                            {
                                _pendingAndroidInstallApkPath = apkPath;
                                _pendingAndroidInstallInfo = info;
                                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                                using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + UnityEngine.Application.identifier))
                                using (var permIntent = new AndroidJavaObject("android.content.Intent", "android.settings.MANAGE_UNKNOWN_APP_SOURCES", uri))
                                {
                                    permIntent.Call<AndroidJavaObject>("addFlags", 0x10000000); // FLAG_ACTIVITY_NEW_TASK
                                    activity.Call("startActivity", permIntent);
                                }
                                StatusMessage?.Invoke("Hãy bật [Cho phép cài ứng dụng từ nguồn này] rồi bấm Quay lại — game sẽ tự mở trình cài ngay!");
                                return;
                            }
                        }
                    }

                    _pendingAndroidInstallApkPath = string.Empty;
                    _pendingAndroidInstallInfo = null;

                    using (AndroidJavaObject appContext = activity.Call<AndroidJavaObject>("getApplicationContext"))
                    using (AndroidJavaObject fileObj = new AndroidJavaObject("java.io.File", apkPath))
                    using (AndroidJavaClass fileProvider = new AndroidJavaClass("androidx.core.content.FileProvider"))
                    {
                        string pkgName = appContext != null ? appContext.Call<string>("getPackageName") : UnityEngine.Application.identifier;
                        string authority = pkgName + ".gtlfileprovider";
                        AndroidJavaObject contentUri = fileProvider.CallStatic<AndroidJavaObject>("getUriForFile", appContext ?? activity, authority, fileObj);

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
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[GheTenLua AutoUpdater] Android FileProvider install failed: " + ex);
                StatusMessage?.Invoke("Không mở được trình cài APK (" + ex.Message + "). Đang mở link tải trực tiếp...");
                UnityEngine.Application.OpenURL(info.DownloadUrl);
            }
#else
            StatusMessage?.Invoke("Đã tải APK xong: " + apkPath);
#endif
        }

        private void OnApplicationFocus(bool hasFocus)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!hasFocus || string.IsNullOrEmpty(_pendingAndroidInstallApkPath)) return;
            if (!File.Exists(_pendingAndroidInstallApkPath))
            {
                _pendingAndroidInstallApkPath = string.Empty;
                return;
            }
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var pm = activity?.Call<AndroidJavaObject>("getPackageManager"))
                {
                    if (pm != null && pm.Call<bool>("canRequestPackageInstalls"))
                    {
                        string apk = _pendingAndroidInstallApkPath;
                        RocketReleaseInfo inf = _pendingAndroidInstallInfo;
                        _pendingAndroidInstallApkPath = string.Empty;
                        _pendingAndroidInstallInfo = null;
                        InstallAndroidApk(apk, inf);
                    }
                }
            }
            catch { }
#endif
        }

        private void OnDestroy()
        {
            try { _activeDownloadReq?.Abort(); } catch { }
        }
    }
}
