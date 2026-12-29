using System;
using System.Reflection;
using UnityEditor;

namespace Core.Editor.CI
{
    internal static class LitMotionEditorShutdown
    {
        [InitializeOnLoadMethod]
        private static void Register() => EditorApplication.quitting += DisposeAllocators;

        private static void DisposeAllocators()
        {
            var factory = Type.GetType("LitMotion.RewindableAllocatorFactory, LitMotion", throwOnError: true);
            var dispose = factory.GetMethod("Dispose", BindingFlags.NonPublic | BindingFlags.Static);
            if (dispose == null) throw new MissingMethodException(factory.FullName, "Dispose");
            dispose.Invoke(null, null);
        }
    }
}
