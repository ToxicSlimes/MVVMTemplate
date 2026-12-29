using Core.Domain.UI;
using UnityEngine;

namespace Core.Abstractions.Popup
{
    internal static class PopupTriggerParameters
    {
        internal static PopupShowParams Create(PopupTriggerType triggerType, PopupPosition position,
            Vector2 offset, float screenPadding)
        {
            var showParams = new PopupShowParams()
                .SetPosition(position)
                .SetOffset(offset)
                .SetScreenPadding(screenPadding);

            if (triggerType == PopupTriggerType.Hover)
                showParams.SetExclusive();

            return showParams;
        }
    }
}
