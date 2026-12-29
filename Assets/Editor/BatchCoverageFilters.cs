using UnityEngine.TestTools;

namespace UnityEditor.TestTools.CodeCoverage
{
    internal static class BatchCoverageFilters
    {
        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            var commandLine = CommandLineManager.instance;
            if (!commandLine.batchmode || !commandLine.runTests || commandLine.runFromCommandLine ||
                !Coverage.enabled || commandLine.assemblyFiltering.includedAssemblies != null)
                return;

            var preferences = CoveragePreferences.instance;
            commandLine.assemblyFiltering.Parse(
                preferences.GetString("IncludeAssemblies", AssemblyFiltering.GetUserOnlyAssembliesString()),
                string.Empty);
            commandLine.pathFiltering.Parse(
                preferences.GetStringForPaths("PathsToInclude", string.Empty),
                preferences.GetStringForPaths("PathsToExclude", string.Empty));
        }
    }
}
