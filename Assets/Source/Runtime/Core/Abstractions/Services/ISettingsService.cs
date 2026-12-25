using System.Collections.Generic;
using Core.Abstractions.MVVM.Models.Settings;

namespace Core.Abstractions.Services
{
    public interface ISettingsService
    {
        IReadOnlyList<string> RawResolutionLabels { get; }
        void Load(ISettingsModel model);
        void Apply(ISettingsModel model);
        void ResetDrafts();
        void DiscardDrafts(ISettingsModel model);
    }

    public interface ISettingsParticipant
    {
        void StageDraft(ISettingsWriter batch);
        void ApplyDraft();
        void ResetDraft();
        void DiscardDraft();
    }

    public interface ISettingsWriter
    {
        void Stage<T>(string key, T data);
    }
}
