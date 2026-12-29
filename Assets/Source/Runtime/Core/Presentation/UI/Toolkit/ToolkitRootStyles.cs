using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.UI.Toolkit
{
    internal static class ToolkitRootStyles
    {
        internal static bool TryPrepareDocument(Behaviour owner, ref UIDocument document, VisualTreeAsset layout,
            out VisualElement root)
        {
            if (document == null)
                document = owner.GetComponent<UIDocument>();
            if (document == null)
            {
                root = null;
                return false;
            }

            ToolkitPanelSettingsBootstrap.Apply(document);
            if (layout != null && document.visualTreeAsset != layout)
                document.visualTreeAsset = layout;
            root = document.rootVisualElement;
            return true;
        }

        internal static void Replace(ref VisualElement current, VisualElement root, Action releaseBindings)
        {
            if (ReferenceEquals(current, root))
                return;

            current?.UnregisterCallback<AttachToPanelEvent>(OnRootAttachedToPanel);
            releaseBindings();
            current = root;
        }

        internal static void Apply(ref VisualElement root, VisualTreeAsset layout, StyleSheet[] styleSheets)
        {
            if (root == null)
                return;

            if (root.childCount == 0 && layout != null)
                layout.CloneTree(root);
            root.style.flexGrow = 1f;
            ApplyStyleSheets(ref root, styleSheets);
            EnsureDropdownPopupStyles(root);
        }

        internal static void SetVisibility(VisualElement root, bool visible)
        {
            if (root == null)
                return;

            root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            root.style.opacity = visible ? 1f : 0f;
        }

        private static void EnsureDropdownPopupStyles(VisualElement root)
        {
            if (root == null)
                return;

            if (root.panel?.visualTree != null)
            {
                ToolkitDropdownPopupStyles.EnsureApplied(root.panel.visualTree);
                return;
            }

            root.RegisterCallback<AttachToPanelEvent>(OnRootAttachedToPanel);
        }

        private static void OnRootAttachedToPanel(AttachToPanelEvent evt)
        {
            var target = evt.currentTarget as VisualElement;
            target?.UnregisterCallback<AttachToPanelEvent>(OnRootAttachedToPanel);
            if (evt.destinationPanel?.visualTree != null)
                ToolkitDropdownPopupStyles.EnsureApplied(evt.destinationPanel.visualTree);
        }

        private static void ApplyStyleSheets(ref VisualElement root, StyleSheet[] styleSheets)
        {
            if (root == null || styleSheets == null)
                return;

            foreach (var sheet in styleSheets)
            {
                if (sheet != null && !root.styleSheets.Contains(sheet))
                    root.styleSheets.Add(sheet);
            }
        }
    }
}
