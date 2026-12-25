using System;
using System.Collections.Generic;
using Core.Abstractions.Services;
using UnityEngine;

namespace Services
{
  public class PrefsService : IPrefsService
  {
    public void Save<T>(string key, T data)
    {
      if (string.IsNullOrEmpty(key))
        return;
            
      if (data == null)
      {
        if (!PlayerPrefs.HasKey(key))
          return;
                
        PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
                
        return;
      }
            
      var json = JsonUtility.ToJson(data);
      PlayerPrefs.SetString(key, json);
      PlayerPrefs.Save();
    }

    public T Load<T>(string key)
    {
      if (string.IsNullOrEmpty(key))
        return default;
            
      var json = ReadValue(key);
            
      return string.IsNullOrEmpty(json) ? default : JsonUtility.FromJson<T>(json);
    }

    public bool HasKey(string key)
    {
      return !string.IsNullOrEmpty(key) && PlayerPrefs.HasKey(key);
    }

    public void Delete(string key)
    {
      if (string.IsNullOrEmpty(key))
        return;
            
      if (!PlayerPrefs.HasKey(key))
        return;
            
      PlayerPrefs.DeleteKey(key);
      PlayerPrefs.Save();
    }

    public void SaveSettings(Action<ISettingsWriter> stage)
    {
      var batch = new SettingsBatch();
      stage(batch);
      var writes = batch.Writes.ConvertAll(write =>
        (write.Key, write.Value, Before: ReadValue(write.Key)));
      var attempted = 0;
      var flushAttempted = false;
      try
      {
        foreach (var write in writes)
        {
          attempted++;
          WriteSettingsValue(write.Key, write.Value);
        }

        flushAttempted = true;
        FlushSettings();
      }
      catch (Exception failure)
      {
        var rollbackFailures = new List<Exception>();
        for (var i = attempted - 1; i >= 0; i--)
        {
          var write = writes[i];
          try
          {
            if (write.Before == null)
              DeleteSettingsValue(write.Key);
            else
              WriteSettingsValue(write.Key, write.Before);
          }
          catch (Exception rollbackFailure)
          {
            rollbackFailures.Add(rollbackFailure);
          }
        }

        if (flushAttempted && rollbackFailures.Count == 0)
        {
          try
          {
            FlushSettings();
          }
          catch (Exception rollbackFailure)
          {
            rollbackFailures.Add(rollbackFailure);
          }
        }

        if (rollbackFailures.Count == 0)
          throw;

        rollbackFailures.Insert(0, failure);
        throw new AggregateException("Settings write and rollback both failed", rollbackFailures);
      }
    }

    protected virtual string ReadValue(string key) => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
    protected virtual void WriteSettingsValue(string key, string value) => PlayerPrefs.SetString(key, value);
    protected virtual void DeleteSettingsValue(string key) => PlayerPrefs.DeleteKey(key);
    protected virtual void FlushSettings() => PlayerPrefs.Save();

    private sealed class SettingsBatch : ISettingsWriter
    {
      public readonly List<(string Key, string Value)> Writes = new();

      public void Stage<T>(string key, T data)
      {
        if (string.IsNullOrEmpty(key))
          throw new ArgumentException("Settings key is required", nameof(key));
        if (data == null)
          throw new ArgumentNullException(nameof(data));
        if (Writes.Exists(write => write.Key == key))
          throw new InvalidOperationException($"Settings key already staged: {key}");

        Writes.Add((key, JsonUtility.ToJson(data)));
      }
    }
  }
}