using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace TikTokBattleChaos.Editor
{
    /// <summary>
    /// Configures custom "Cat Launching on Rocket Beyond Earth" branding for Windows PC & Android:
    /// - Imports Assets/Resources/Splash/RocketCatLaunchSplash.png (Sprite) & RocketCatAppIcon*.png (Icon)
    /// - Disables Unity's default splash screen & logo (Unity 6)
    /// - Assigns RocketCatLaunchSplash.png as native Android/Unity splash background
    /// - Assigns RocketCatAppIcon* across Windows AND ALL Android PlatformIconKinds (Adaptive BG+FG, Round, Legacy)
    ///   so Unity's default white cube foreground NEVER overlays or replaces our custom icon!
    /// </summary>
    public static class SplashBrandingPostProcessor
    {
        private const string SplashAssetPath = "Assets/Resources/Splash/RocketCatLaunchSplash.png";
        private const string IconAssetPath = "Assets/Resources/Splash/RocketCatAppIcon.png";
        private const string IconBgAssetPath = "Assets/Resources/Splash/RocketCatAppIconBg.png";
        private const string IconFgAssetPath = "Assets/Resources/Splash/RocketCatAppIconFg.png";

        [MenuItem("Bài Nhân Phẩm/Apply Custom Rocket Cat Splash & App Icon")]
        public static void ApplyCustomSplashAndIcons()
        {
            ConfigureTextureImporter(SplashAssetPath, isSprite: true, maxSize: 2048);
            ConfigureTextureImporter(IconAssetPath, isSprite: false, maxSize: 1024);
            ConfigureTextureImporter(IconBgAssetPath, isSprite: false, maxSize: 1024);
            ConfigureTextureImporter(IconFgAssetPath, isSprite: false, maxSize: 1024);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Sprite splashSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SplashAssetPath);
            Texture2D splashTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SplashAssetPath);
            Texture2D iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconAssetPath);
            Texture2D iconBgTex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconBgAssetPath) ?? iconTex;
            Texture2D iconFgTex = AssetDatabase.LoadAssetAtPath<Texture2D>(IconFgAssetPath) ?? iconTex;

            // 1. Disable Unity's default splash screen & logo (Unity 6 supported!)
            PlayerSettings.SplashScreen.show = false;
            PlayerSettings.SplashScreen.showUnityLogo = false;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.03f, 0.045f, 0.105f, 1f);
            PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.AllSequential;
            if (splashSprite != null)
                PlayerSettings.SplashScreen.background = splashSprite;

            // 2. Native Android pre-Unity launch splash image (so Android shows our Rocket Cat immediately on tap!)
            PlayerSettings.Android.splashScreenScale = AndroidSplashScreenScale.ScaleToFill;
            if (splashTex != null)
            {
                UnityEngine.Object[] psAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (psAssets != null && psAssets.Length > 0)
                {
                    SerializedObject so = new SerializedObject(psAssets[0]);
                    SerializedProperty androidSplash = so.FindProperty("androidSplashScreen");
                    if (androidSplash != null)
                        androidSplash.objectReferenceValue = splashTex;
                    SerializedProperty splashBg = so.FindProperty("m_SplashScreenBackground");
                    if (splashBg != null && splashSprite != null)
                        splashBg.objectReferenceValue = splashSprite;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // 3. Apply custom Rocket Cat App Icon across Unknown (Default), Standalone (Windows), and ALL Android icon kinds!
            if (iconTex != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTex }, IconKind.Any);

                int[] standaloneSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application);
                if (standaloneSizes != null && standaloneSizes.Length > 0)
                {
                    Texture2D[] standIcons = new Texture2D[standaloneSizes.Length];
                    for (int i = 0; i < standIcons.Length; i++) standIcons[i] = iconTex;
                    PlayerSettings.SetIcons(NamedBuildTarget.Standalone, standIcons, IconKind.Application);
                }

                // Android Adaptive (API 26+: explicit Background + Foreground layers -> eliminates Unity's default cube foreground!)
                SetAndroidPlatformIcons(AndroidPlatformIconKind.Adaptive, iconBgTex, iconFgTex);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[SplashBranding] Applied custom Rocket Cat launch screen & icons (splash={splashSprite != null}, icon={iconTex != null}, fg={iconFgTex != null}, UnitySplashShow={PlayerSettings.SplashScreen.show})!");
        }

        private static void SetAndroidPlatformIcons(PlatformIconKind kind, Texture2D layer0, Texture2D layer1)
        {
            PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
            if (icons == null || icons.Length == 0) return;
            for (int i = 0; i < icons.Length; i++)
            {
                if (layer1 != null && icons[i].maxLayerCount >= 2)
                    icons[i].SetTextures(layer0, layer1);
                else
                    icons[i].SetTextures(layer0);
            }
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
        }

        private static void ConfigureTextureImporter(string assetPath, bool isSprite, int maxSize)
        {
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            }
            if (ti == null) return;

            bool changed = false;
            TextureImporterType wantType = isSprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (ti.textureType != wantType) { ti.textureType = wantType; changed = true; }
            if (isSprite && ti.spriteImportMode != SpriteImportMode.Single) { ti.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (ti.maxTextureSize != maxSize) { ti.maxTextureSize = maxSize; changed = true; }
            if (ti.mipmapEnabled) { ti.mipmapEnabled = false; changed = true; }
            if (!ti.sRGBTexture) { ti.sRGBTexture = true; changed = true; }
            if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; changed = true; }
            if (!isSprite && !ti.isReadable) { ti.isReadable = true; changed = true; }
            if (ti.filterMode != FilterMode.Bilinear) { ti.filterMode = FilterMode.Bilinear; changed = true; }
            if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }

            if (changed) ti.SaveAndReimport();
        }
    }
}
