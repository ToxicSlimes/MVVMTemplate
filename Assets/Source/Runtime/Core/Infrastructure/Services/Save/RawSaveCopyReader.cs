using System;
using System.IO;
using Core.Abstractions.Results;
using Core.Abstractions.Services.Save;

namespace Core.Infrastructure.Services.Save
{
    internal static class RawSaveCopyReader
    {
        internal static RawSaveCopies ReadCopies(string rootPath, string pathKey, string path)
        {
            FileRawSavePaths.EnsurePathStillSafe(rootPath, pathKey, path);
            var primary = Read(FileRawSavePaths.EnsureDerivedPathSafe(rootPath, path), pathKey, out var primaryMissing);
            var backup = Read(FileRawSavePaths.EnsureDerivedPathSafe(rootPath, path + FileRawSavePaths.BackupSuffix),
                pathKey + FileRawSavePaths.BackupSuffix, out var backupMissing);
            return new RawSaveCopies(primary, backup, primaryMissing && backupMissing);
        }

        private static OperationResult<byte[]> Read(string path, string displayPath, out bool missing)
        {
            missing = false;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > FileRawSaveStore.MaxSaveFileSizeBytes)
                    return OperationResult<byte[]>.Failure(
                        $"Save file exceeds maximum size of {FileRawSaveStore.MaxSaveFileSizeBytes} bytes: {displayPath}");

                var bytes = new byte[(int)stream.Length];
                var offset = 0;
                while (offset < bytes.Length)
                {
                    var read = stream.Read(bytes, offset, bytes.Length - offset);
                    if (read == 0)
                        return OperationResult<byte[]>.Failure($"Unexpected end of save file: {displayPath}");
                    offset += read;
                }

                return OperationResult<byte[]>.Success(bytes);
            }
            catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                missing = true;
                return OperationResult<byte[]>.Failure($"Save file not found: {displayPath}");
            }
            catch (Exception exception)
            {
                return OperationResult<byte[]>.Failure(exception.Message);
            }
        }
    }
}
