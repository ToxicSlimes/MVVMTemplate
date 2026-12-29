using System;
using System.IO;
using System.Text;
using Core.Domain.Models.Cache;
using Newtonsoft.Json;
using ILogger = Core.Abstractions.Services.ILogger;

namespace Core.Infrastructure.Services.Cache
{
    internal static class DiskCacheCleanup
    {
        internal static void Run(string cacheDirectory, string fileExtension, CacheConfig config, ILogger logger)
        {
            try
            {
                if (!Directory.Exists(cacheDirectory))
                    return;

                var files = Directory.GetFiles(cacheDirectory, "*" + fileExtension);
                var removedCount = 0;
                var maxAge = TimeSpan.FromDays(config.MaxAgeDays);

                foreach (var file in files)
                {
                    try
                    {
                        var shouldRemove = false;
                        var fileAge = DateTime.UtcNow - File.GetLastWriteTimeUtc(file);

                        if (fileAge > maxAge)
                        {
                            shouldRemove = true;
                        }
                        else
                        {
                            var json = File.ReadAllText(file, Encoding.UTF8);
                            var entry = JsonConvert.DeserializeObject<CacheEntry>(json);
                            if (entry != null && entry.SchemaVersion != config.SchemaVersion)
                                shouldRemove = true;
                        }

                        if (shouldRemove)
                        {
                            File.Delete(file);
                            removedCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Warn("[Cache] Cleanup file error: {0}", ex.Message);
                    }
                }

                if (removedCount > 0)
                    logger.Info("[Cache] Cleanup removed {0} files", removedCount);
            }
            catch (Exception ex)
            {
                logger.Warn("[Cache] Cleanup error: {0}", ex.Message);
            }
        }
    }
}
