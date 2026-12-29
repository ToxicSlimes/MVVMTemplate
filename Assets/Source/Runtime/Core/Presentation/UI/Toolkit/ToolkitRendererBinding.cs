#if UNITY_6000_5_OR_NEWER
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.UI.Toolkit
{
    internal struct ToolkitRendererBinding
    {
        private bool _registered;
        private int _version;
        private bool _hasVersion;

        internal void EnsureRegistered(Behaviour owner, ref PanelRenderer renderer, VisualTreeAsset layout,
            PanelRenderer.VersionedUIReloadCallback onReload)
        {
            if (renderer == null)
                renderer = owner.GetComponent<PanelRenderer>();
            if (renderer == null || !owner.isActiveAndEnabled)
                return;
            ToolkitPanelSettingsBootstrap.Apply(renderer);
            if (layout != null && renderer.visualTreeAsset != layout)
                renderer.visualTreeAsset = layout;
            if (!_registered)
            {
                _registered = true;
                renderer.RegisterUIReloadCallback(onReload);
            }
        }

        internal void Unregister(PanelRenderer renderer, PanelRenderer.VersionedUIReloadCallback onReload)
        {
            if (_registered && renderer != null)
                renderer.UnregisterUIReloadCallback(onReload);
            _registered = false;
            _hasVersion = false;
        }

        internal bool AcceptReload(PanelRenderer expected, PanelRenderer renderer, VisualElement currentRoot,
            VisualElement root, int version)
        {
            if (!_registered || renderer != expected)
                return false;
            if (_hasVersion && version == _version && ReferenceEquals(root, currentRoot))
                return false;
            _hasVersion = true;
            _version = version;
            return true;
        }
    }
}
#endif
