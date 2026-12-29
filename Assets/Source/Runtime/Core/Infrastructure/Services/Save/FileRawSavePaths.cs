using System;
using System.IO;
using Core.Infrastructure.Services.Save.Files;

namespace Core.Infrastructure.Services.Save
{
    internal static class FileRawSavePaths
    {
        internal const string BackupSuffix = ".bak";
        internal const string TempSuffix = ".tmp";

        internal static bool TryResolveSlot(string rootPath, string pathKey, out string path)
        {
            path = null;

            return IsSlotSyntaxValid(pathKey) && FilePathUtility.TryResolve(rootPath, pathKey, out path);
        }

        internal static bool IsSlotSyntaxValid(string pathKey) =>
            !string.IsNullOrWhiteSpace(pathKey) &&
            pathKey[pathKey.Length - 1] is not ('/' or '\\') &&
            !HasUnsafeSegment(pathKey) &&
            !HasReservedSegment(pathKey) &&
            !Path.IsPathRooted(pathKey);

        private static bool HasReservedSegment(string pathKey)
        {
            var segments = pathKey.Split(
                new[] { '/', '\\' },
                StringSplitOptions.RemoveEmptyEntries);

            for (var i = 0; i < segments.Length; i++)
            {
                var normalized = segments[i].TrimEnd(' ', '.');
                if (normalized.EndsWith(BackupSuffix, StringComparison.OrdinalIgnoreCase) ||
                    normalized.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private static bool HasUnsafeSegment(string pathKey)
        {
            var segments = pathKey.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
            var invalidCharacters = Path.GetInvalidFileNameChars();

            if (segments.Length == 0)
                return true;

            for (var i = 0; i < segments.Length; i++)
            {
                var segment = segments[i];
                if (segment is "." or ".." ||
                    segment.EndsWith(" ", StringComparison.Ordinal) ||
                    segment.EndsWith(".", StringComparison.Ordinal) ||
                    segment.IndexOf(':') >= 0 ||
                    segment.IndexOfAny(invalidCharacters) >= 0)
                    return true;
            }

            return false;
        }

        internal static void EnsurePathStillSafe(string rootPath, string pathKey, string expectedPath)
        {
            if (TryResolveSlot(rootPath, pathKey, out var currentPath) == false ||
                string.Equals(currentPath, expectedPath, StringComparison.OrdinalIgnoreCase) == false)
                throw new IOException($"Save path became unsafe: {pathKey}");
        }

        internal static string EnsureDerivedPathSafe(string rootPath, string path)
        {
            if (FilePathUtility.IsContainedAndLinkFree(rootPath, path) == false)
                throw new IOException($"Derived save path is unsafe: {path}");

            return path;
        }
    }
}
