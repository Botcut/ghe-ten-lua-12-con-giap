using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.Compilation;

namespace TikTokBattleChaos.Editor
{
    public static class TestDiagnostics
    {
        public static string Diagnose()
        {
            var assemblies = CompilationPipeline.GetAssemblies();
            var testAssemblies = assemblies.Where(a => a.name.Contains("Test") || a.name.Contains("TikTok")).Select(a => $"{a.name} (flags: {a.flags})").ToList();

            var loadedAssemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.Contains("TikTok")).Select(a => a.GetName().Name).ToList();

            string res = $"Compiled matching: {string.Join(", ", testAssemblies)}\nLoaded domain matching: {string.Join(", ", loadedAssemblies)}";
            Debug.Log(res);
            return res;
        }
    }
}
