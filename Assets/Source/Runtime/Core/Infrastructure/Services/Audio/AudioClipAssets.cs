using System.Collections.Generic;
using System.Linq;
using Core.Domain.Audio;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace Core.Infrastructure.Services.Audio
{
    internal sealed class AudioClipAssets
    {
        private readonly Dictionary<object, Load> _loads = new();

        internal static bool TryGetWeightedClip(List<AudioClipEntry> clips, out AudioClipEntry result)
        {
            result = default;

            if (clips == null || clips.Count == 0)
                return false;

            if (clips.Count == 1)
            {
                result = clips[0];
                return result.HasClip;
            }

            var totalWeight = clips.Sum(c => c.Weight);
            if (totalWeight == 0)
            {
                result = clips[UnityEngine.Random.Range(0, clips.Count)];
                return result.HasClip;
            }

            var random = UnityEngine.Random.Range(0, totalWeight);
            var current = 0;

            foreach (var clip in clips)
            {
                current += clip.Weight;
                if (random < current)
                {
                    result = clip;
                    return result.HasClip;
                }
            }

            result = clips[^1];
            return result.HasClip;
        }

        internal UniTask<AudioClip> LoadAsync(AudioClipEntry entry)
        {
            if (entry.LegacyClip != null)
                return UniTask.FromResult(entry.LegacyClip);

            var reference = entry.ClipReference;
            if (reference == null || !reference.RuntimeKeyIsValid())
                return UniTask.FromResult<AudioClip>(null);

            var key = reference.RuntimeKey;
            if (!_loads.TryGetValue(key, out var load))
            {
                load = new Load(Addressables.LoadAssetAsync<AudioClip>(key), () => _loads.Remove(key));
                _loads.Add(key, load);
                load.Observe();
            }

            return load.Completion.Task;
        }

        internal void Clear()
        {
            foreach (var load in _loads.Values)
                load.Release();
            _loads.Clear();
        }

        private sealed class Load
        {
            private AsyncOperationHandle<AudioClip> _handle;
            private readonly System.Action _remove;
            private bool _released;

            internal UniTaskCompletionSource<AudioClip> Completion { get; } = new();

            internal Load(AsyncOperationHandle<AudioClip> handle, System.Action remove)
            {
                _handle = handle;
                _remove = remove;
            }

            internal void Observe()
            {
                if (_handle.IsDone) Complete(_handle);
                else _handle.Completed += Complete;
            }

            private void Complete(AsyncOperationHandle<AudioClip> handle)
            {
                if (_released) return;
                var clip = handle.Status == AsyncOperationStatus.Succeeded ? handle.Result : null;
                if (clip == null)
                {
                    _remove();
                    Release();
                }
                else Completion.TrySetResult(clip);
            }

            internal void Release()
            {
                if (_released) return;
                _released = true;
                var handle = _handle;
                _handle = default;
                handle.Completed -= Complete;
                Addressables.Release(handle);
                Completion.TrySetResult(null);
            }
        }
    }
}
