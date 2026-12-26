using System;
using System.IO;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEditor;

namespace TikTokBattleChaos.Editor
{
    public static class TestRunnerHelper
    {
        static TestRunnerHelper()
        {
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                var asmName = new AssemblyName(args.Name).Name;
                var path = Path.GetFullPath($"Library/ScriptAssemblies/{asmName}.dll");
                if (File.Exists(path))
                {
                    try
                    {
                        return Assembly.Load(File.ReadAllBytes(path));
                    }
                    catch { }
                }
                return null;
            };
        }

        public static string RunDirectEditModeTests()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== DIRECT EXECUTION OF EDITMODE TESTS ===");

            var editModeTestType = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch { return new Type[0]; }
                })
                .FirstOrDefault(t => t.FullName == "TikTokBattleChaos.Tests.EditMode.EditModeTests");

            if (editModeTestType == null)
            {
                var asmPath = Path.GetFullPath("Library/ScriptAssemblies/TikTokBattleChaos.Tests.EditMode.dll");
                if (File.Exists(asmPath))
                {
                    var bytes = File.ReadAllBytes(asmPath);
                    var asm = Assembly.Load(bytes);
                    editModeTestType = asm.GetType("TikTokBattleChaos.Tests.EditMode.EditModeTests");
                }
            }

            if (editModeTestType == null)
            {
                sb.AppendLine("ERROR: Could not find type TikTokBattleChaos.Tests.EditMode.EditModeTests in AppDomain.");
                return sb.ToString();
            }

            object testInstance = Activator.CreateInstance(editModeTestType);
            var testMethods = editModeTestType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttributes(false).Any(attr => attr.GetType().Name == "TestAttribute"))
                .OrderBy(m => m.Name)
                .ToList();

            int pass = 0;
            int fail = 0;

            foreach (var m in testMethods)
            {
                try
                {
                    m.Invoke(testInstance, null);
                    pass++;
                    sb.AppendLine($"[PASS] {m.Name}");
                }
                catch (TargetInvocationException ex)
                {
                    fail++;
                    sb.AppendLine($"[FAIL] {m.Name}: {ex.InnerException?.Message}\n{ex.InnerException?.StackTrace}");
                }
                catch (Exception ex)
                {
                    fail++;
                    sb.AppendLine($"[FAIL] {m.Name}: {ex.Message}\n{ex.StackTrace}");
                }
            }

            sb.AppendLine($"=== RESULTS: {pass} PASSED, {fail} FAILED ===");
            return sb.ToString();
        }

        public static string RunDirectPlayModeTests()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== DIRECT EXECUTION OF PLAYMODE TESTS ===");

            // Ensure dependencies loaded
            string[] deps = new[] { "TikTokBattleChaos.Core", "TikTokBattleChaos.Integration", "TikTokBattleChaos.Application", "TikTokBattleChaos.Presentation" };
            foreach (var dep in deps)
            {
                var path = Path.GetFullPath($"Library/ScriptAssemblies/{dep}.dll");
                if (File.Exists(path))
                {
                    try { Assembly.Load(File.ReadAllBytes(path)); } catch { }
                }
            }

            var playModeTestType = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a =>
                {
                    try { return a.GetTypes(); }
                    catch { return new Type[0]; }
                })
                .FirstOrDefault(t => t.FullName == "TikTokBattleChaos.Tests.PlayMode.PlayModeTests");

            if (playModeTestType == null)
            {
                var asmPath = Path.GetFullPath("Library/ScriptAssemblies/TikTokBattleChaos.Tests.PlayMode.dll");
                if (File.Exists(asmPath))
                {
                    var bytes = File.ReadAllBytes(asmPath);
                    var asm = Assembly.Load(bytes);
                    playModeTestType = asm.GetType("TikTokBattleChaos.Tests.PlayMode.PlayModeTests");
                }
            }

            if (playModeTestType == null)
            {
                sb.AppendLine("ERROR: Could not find type TikTokBattleChaos.Tests.PlayMode.PlayModeTests in AppDomain.");
                return sb.ToString();
            }

            var testMethods = playModeTestType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.GetCustomAttributes(false).Any(attr => attr.GetType().Name.Contains("Test")))
                .OrderBy(m => m.Name)
                .ToList();

            int pass = 0;
            int fail = 0;

            var setUpMethod = playModeTestType.GetMethods().FirstOrDefault(m => m.GetCustomAttributes(false).Any(attr => attr.GetType().Name.Contains("SetUp")));
            var tearDownMethod = playModeTestType.GetMethods().FirstOrDefault(m => m.GetCustomAttributes(false).Any(attr => attr.GetType().Name.Contains("TearDown")));

            foreach (var m in testMethods)
            {
                object testInstance = Activator.CreateInstance(playModeTestType);

                try
                {
                    // Run SetUp
                    if (setUpMethod != null)
                    {
                        var setupEnum = setUpMethod.Invoke(testInstance, null) as IEnumerator;
                        if (setupEnum != null)
                        {
                            while (setupEnum.MoveNext()) { }
                        }
                    }

                    // Run Test
                    var resultEnum = m.Invoke(testInstance, null) as IEnumerator;
                    if (resultEnum != null)
                    {
                        while (resultEnum.MoveNext()) { }
                    }

                    // Run TearDown
                    if (tearDownMethod != null)
                    {
                        var tearEnum = tearDownMethod.Invoke(testInstance, null) as IEnumerator;
                        if (tearEnum != null)
                        {
                            while (tearEnum.MoveNext()) { }
                        }
                    }

                    pass++;
                    sb.AppendLine($"[PASS] {m.Name}");
                }
                catch (TargetInvocationException ex)
                {
                    fail++;
                    sb.AppendLine($"[FAIL] {m.Name}: {ex.InnerException?.Message}\n{ex.InnerException?.StackTrace}");
                }
                catch (Exception ex)
                {
                    fail++;
                    sb.AppendLine($"[FAIL] {m.Name}: {ex.Message}\n{ex.StackTrace}");
                }
            }

            sb.AppendLine($"=== RESULTS: {pass} PASSED, {fail} FAILED ===");
            return sb.ToString();
        }
    }
}
