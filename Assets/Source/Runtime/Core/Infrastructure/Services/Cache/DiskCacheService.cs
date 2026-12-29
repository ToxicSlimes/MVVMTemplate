using System;
using System.IO;
using System.Text;
using System.Threading;
using Core.Abstractions.Services;
using Core.Domain.Models.Cache;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using ILogger = Core.Abstractions.Services.ILogger;

namespace Core.Infrastructure.Services.Cache
{
    public class DiskCacheService : ICacheService
    {
        private readonly ILogger _logger;
        private readonly CacheConfig _config;
        private readonly string _cacheDirectory;
        private readonly DiskCacheCodec _codec;

        private const string CacheFileExtension = ".cache";

        public DiskCacheService(ILogger logger, CacheConfig config, string cacheDirectory = null)
        {
            _logger = logger;
            _config = config;
            _cacheDirectory = cacheDirectory ?? Path.Combine(UnityEngine.Application.persistentDataPath, "Cache");
            _codec = new DiskCacheCodec();

            EnsureCacheDirectoryExists();
        }

        public UniTask<CacheResult<T>> GetAsync<T>(string key, CancellationToken ct = default)
        {
            try
            {
                var filePath = GetFilePath(key);

                if (!File.Exists(filePath))
                    return UniTask.FromResult(CacheResult<T>.Miss());

                var json = File.ReadAllText(filePath, Encoding.UTF8);
                var entry = JsonConvert.DeserializeObject<CacheEntry>(json);

                if (entry == null)
                    return UniTask.FromResult(CacheResult<T>.Miss());

                if (entry.SchemaVersion != _config.SchemaVersion)
                {
                    _logger.Debug("[Cache] MISS {0} (schema mismatch: {1} != {2})", key, entry.SchemaVersion, _config.SchemaVersion);
                    return UniTask.FromResult(CacheResult<T>.Miss());
                }

                if (entry.ExpiresAtTicks < DateTime.UtcNow.Ticks)
                {
                    _logger.Debug("[Cache] MISS {0} (expired)", key);
                    return UniTask.FromResult(CacheResult<T>.Miss());
                }

                var decryptedJson = _codec.Decrypt(entry.EncryptedData, entry.IV);
                var data = JsonConvert.DeserializeObject<T>(decryptedJson);

                _logger.Debug("[Cache] HIT {0}", key);
                return UniTask.FromResult(CacheResult<T>.Hit(data, entry.ContentHash));
            }
            catch (Exception ex)
            {
                _logger.Warn("[Cache] GET error {0}: {1}", key, ex.Message);
                return UniTask.FromResult(CacheResult<T>.Miss());
            }
        }

        public UniTask SetAsync<T>(string key, T data, TimeSpan? ttl = null, CancellationToken ct = default)
        {
            try
            {
                var effectiveTtl = ttl ?? _config.DefaultTtl;
                var dataJson = JsonConvert.SerializeObject(data);
                var contentHash = DiskCacheCodec.ComputeHash(dataJson);
                var (encryptedBase64, ivBase64) = _codec.Encrypt(dataJson);

                var now = DateTime.UtcNow;
                var entry = new CacheEntry
                {
                    ContentHash = contentHash,
                    EncryptedData = encryptedBase64,
                    IV = ivBase64,
                    CreatedAtTicks = now.Ticks,
                    ExpiresAtTicks = (now + effectiveTtl).Ticks,
                    SchemaVersion = _config.SchemaVersion
                };

                var entryJson = JsonConvert.SerializeObject(entry);
                var filePath = GetFilePath(key);

                EnsureCacheDirectoryExists();
                File.WriteAllText(filePath, entryJson, Encoding.UTF8);

                _logger.Debug("[Cache] SET {0} ttl={1}m", key, effectiveTtl.TotalMinutes);
            }
            catch (Exception ex)
            {
                _logger.Warn("[Cache] SET error {0}: {1}", key, ex.Message);
            }

            return UniTask.CompletedTask;
        }

        public UniTask RemoveAsync(string key)
        {
            try
            {
                var filePath = GetFilePath(key);
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                    _logger.Debug("[Cache] REMOVE {0}", key);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("[Cache] REMOVE error {0}: {1}", key, ex.Message);
            }

            return UniTask.CompletedTask;
        }

        public UniTask ClearAllAsync()
        {
            try
            {
                if (!Directory.Exists(_cacheDirectory))
                    return UniTask.CompletedTask;

                var files = Directory.GetFiles(_cacheDirectory, "*" + CacheFileExtension);
                foreach (var file in files)
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("[Cache] ClearAll delete error: {0}", ex.Message);
                    }
                }

                _logger.Info("[Cache] Cleared all ({0} files)", files.Length);
            }
            catch (Exception ex)
            {
                _logger.Warn("[Cache] ClearAll error: {0}", ex.Message);
            }

            return UniTask.CompletedTask;
        }

        public UniTask CleanupAsync()
        {
            DiskCacheCleanup.Run(_cacheDirectory, CacheFileExtension, _config, _logger);
            return UniTask.CompletedTask;
        }

        private string GetFilePath(string key)
        {
            var keyHash = DiskCacheCodec.ComputeHash(key);
            return Path.Combine(_cacheDirectory, keyHash + CacheFileExtension);
        }

        private void EnsureCacheDirectoryExists()
        {
            if (!Directory.Exists(_cacheDirectory))
                Directory.CreateDirectory(_cacheDirectory);
        }
    }
}
