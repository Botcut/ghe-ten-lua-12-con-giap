using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace TikTokBattleChaos.Editor
{
    /// <summary>
    /// Injects REQUEST_INSTALL_PACKAGES, VIBRATE, RECORD_AUDIO and androidx.core.content.FileProvider
    /// into the generated Gradle unityLibrary manifest (100% compatible with Unity 6 + AGP 9.x) so
    /// RocketAutoUpdater can launch Android's native APK installer seamlessly on API 24+.
    /// NOTE: Intentionally NOT wrapped in #if UNITY_ANDROID so running BuildAndroidApk immediately
    /// after a Windows build NEVER silently skips this post-processor!
    /// </summary>
    public sealed class AndroidAutoUpdatePostProcessor : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 99;

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            const string androidNs = "http://schemas.android.com/apk/res/android";

            // 1. Write res/xml/gtl_file_paths.xml with path="." across all app storage roots (Samsung/Xiaomi/Oppo/Vivo safe!)
            string xmlDir = Path.Combine(unityLibraryPath, "src", "main", "res", "xml");
            Directory.CreateDirectory(xmlDir);
            string pathsXml = Path.Combine(xmlDir, "gtl_file_paths.xml");
            File.WriteAllText(pathsXml,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<paths>\n" +
                "    <external-files-path name=\"gtl_ext_files\" path=\".\" />\n" +
                "    <files-path name=\"gtl_internal_files\" path=\".\" />\n" +
                "    <cache-path name=\"gtl_cache\" path=\".\" />\n" +
                "    <external-cache-path name=\"gtl_ext_cache\" path=\".\" />\n" +
                "</paths>\n");

            // 2. Patch unityLibrary/src/main/AndroidManifest.xml idempotently
            string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath))
            {
                Debug.LogWarning("[GheTenLua] AndroidManifest.xml not found at " + manifestPath);
                return;
            }

            XmlDocument doc = new XmlDocument();
            doc.Load(manifestPath);
            XmlElement manifestNode = doc.DocumentElement;
            if (manifestNode == null) return;

            string[] requiredPerms =
            {
                "android.permission.REQUEST_INSTALL_PACKAGES",
                "android.permission.RECORD_AUDIO",
                "android.permission.MODIFY_AUDIO_SETTINGS",
                "android.permission.VIBRATE"
            };
            foreach (string permName in requiredPerms)
            {
                bool hasPerm = false;
                foreach (XmlNode node in manifestNode.SelectNodes("uses-permission"))
                {
                    XmlAttribute nameAttr = node.Attributes?["android:name"];
                    if (nameAttr != null && nameAttr.Value == permName)
                    {
                        hasPerm = true;
                        break;
                    }
                }
                if (!hasPerm)
                {
                    XmlElement perm = doc.CreateElement("uses-permission");
                    perm.SetAttribute("name", androidNs, permName);
                    manifestNode.PrependChild(perm);
                }
            }

            XmlNode appNode = manifestNode.SelectSingleNode("application");
            if (appNode != null)
            {
                bool hasProvider = false;
                foreach (XmlNode node in appNode.SelectNodes("provider"))
                {
                    XmlAttribute authAttr = node.Attributes?["android:authorities"];
                    if (authAttr != null && authAttr.Value.Contains("gtlfileprovider"))
                    {
                        hasProvider = true;
                        break;
                    }
                }
                if (!hasProvider)
                {
                    XmlElement provider = doc.CreateElement("provider");
                    provider.SetAttribute("name", androidNs, "androidx.core.content.FileProvider");
                    provider.SetAttribute("authorities", androidNs, "${applicationId}.gtlfileprovider");
                    provider.SetAttribute("exported", androidNs, "false");
                    provider.SetAttribute("grantUriPermissions", androidNs, "true");

                    XmlElement meta = doc.CreateElement("meta-data");
                    meta.SetAttribute("name", androidNs, "android.support.FILE_PROVIDER_PATHS");
                    meta.SetAttribute("resource", androidNs, "@xml/gtl_file_paths");
                    provider.AppendChild(meta);
                    appNode.AppendChild(provider);
                }
            }

            doc.Save(manifestPath);
            Debug.Log("[GheTenLua] Injected Android FileProvider & REQUEST_INSTALL_PACKAGES for in-app auto-updater.");

            // 3. Also guarantee launcher legacy fallback app_icon.png uses our Rocket Cat icon (zero Unity cube fallback on any ROM!)
            try
            {
                string gradleRoot = Directory.GetParent(unityLibraryPath)?.FullName;
                string srcIcon = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Resources", "Splash", "RocketCatAppIcon.png"));
                if (!string.IsNullOrEmpty(gradleRoot) && File.Exists(srcIcon))
                {
                    string launcherRes = Path.Combine(gradleRoot, "launcher", "src", "main", "res");
                    if (Directory.Exists(launcherRes))
                    {
                        foreach (string oldIcon in Directory.GetFiles(launcherRes, "app_icon.png", SearchOption.AllDirectories))
                            File.Copy(srcIcon, oldIcon, overwrite: true);
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[GheTenLua] Legacy launcher app_icon sync skipped: " + ex.Message);
            }
        }
    }
}
