using System.Collections.Generic;
using Core.Abstractions.Services;
using Core.Abstractions.Config;
using Core.Abstractions.Services.Ads;
using Core.Abstractions.Services.Platform;
using Core.Infrastructure.Configs.Services;
using Core.Infrastructure.Services.Ads;
using Core.Infrastructure.Services.Audio;
using Core.Infrastructure.Services.Localization;
using Core.Infrastructure.Services.Platform;
using Core.Infrastructure.Services.Data;
using Core.Infrastructure.Services.Cache;
using Core.Domain.Models.Cache;
using Reflex.Core;
using Services;
using UnityEngine;
using ILogger = Core.Abstractions.Services.ILogger;

internal static class CoreServiceBindings
{
  internal static ContainerBuilder AddCoreServices(this ContainerBuilder builder)
  {
    builder.AddSingleton(typeof(PrefsService), typeof(PrefsService), typeof(IPrefsService));
    builder.AddSingleton<ISettingsService>(container => new SettingsService(
      container.Resolve<PrefsService>(), container.Resolve<IEnumerable<ISettingsParticipant>>(),
      container.Resolve<IAudioService>() as AudioService));
    builder.AddSingleton(typeof(LoadSceneService), typeof(ILoadSceneService));
    builder.AddSingleton(typeof(DataPreloadService), typeof(IDataPreloadService));
    builder.AddSingleton<IAdsService>(_ => new NullAdsService());
    builder.AddSingleton<IClipboardService>(_ => new ClipboardService());
    builder.AddSingleton(_ => ResolveEditorOverride<IFileDialogService>(new FileDialogService(), "Core.Editor.Services.Platform.EditorFileDialogService"));
    builder.AddSingleton<IFileSystemService>(_ => new FileSystemService());
    builder.AddSingleton(_ => ResolveEditorOverride<IDialogService>(new DialogService(), "Core.Editor.Services.Platform.EditorDialogService"));
    var cacheConfig = new CacheConfig
    {
      DefaultTtl = System.TimeSpan.FromMinutes(30),
      SchemaVersion = 1,
      MaxAgeDays = 30
    };
    builder.AddSingleton<ICacheService>(container =>
      new DiskCacheService(container.Resolve<ILogger>(), cacheConfig));

    builder.AddSingleton<IAudioService>(container =>
    {
      try
      {
        var configProvider = container.Resolve<IConfigProvider>();
        var audioConfig = configProvider.GetConfig<AudioConfig>();

        if (!AudioConfigAccess.TryGetRuntimeAssets(
              audioConfig,
              out var audioMixer,
              out var soundConfig,
              out var mixerGroupConfig,
              out var audioSourcePrefab))
        {
          Debug.LogWarning("[DI] AudioConfig assets are missing or broken, using NullAudioService");
          return new NullAudioService();
        }

        var go = new GameObject("AudioService");
        Object.DontDestroyOnLoad(go);
        var service = go.AddComponent<AudioService>();

        service.Initialize(
          container.Resolve<IPrefsService>(),
          audioMixer,
          soundConfig,
          mixerGroupConfig,
          audioSourcePrefab
        );

        return service;
      }
      catch (System.Exception ex)
      {
        Debug.LogWarning($"[DI] Failed to initialize AudioService: {ex.Message}");
        return new NullAudioService();
      }
    });

    builder.AddSingleton<ILocalizationService>(container =>
    {
      try
      {
        var configProvider = container.Resolve<IConfigProvider>();
        LocalizationConfig localizationConfig = null;

        try
        {
          localizationConfig = configProvider.GetConfig<LocalizationConfig>();
        }
        catch (System.Exception)
        {
          localizationConfig = null;
        }

        return new LocalizationService(container.Resolve<IPrefsService>(), localizationConfig);
      }
      catch (System.Exception ex)
      {
        Debug.LogWarning($"[DI] Failed to initialize LocalizationService: {ex.Message}");
        return new NullLocalizationService();
      }
    });

    return builder;
  }

  private static T ResolveEditorOverride<T>(T fallback, string editorTypeName)
  {
#if UNITY_EDITOR
    var assemblies = System.AppDomain.CurrentDomain.GetAssemblies();
    for (var i = 0; i < assemblies.Length; i++)
    {
      var type = assemblies[i].GetType(editorTypeName, false);
      if (type == null)
      {
        continue;
      }

      if (!typeof(T).IsAssignableFrom(type))
      {
        continue;
      }

      var instance = System.Activator.CreateInstance(type);
      if (instance is T typed)
      {
        return typed;
      }
    }
#endif
    return fallback;
  }
}
