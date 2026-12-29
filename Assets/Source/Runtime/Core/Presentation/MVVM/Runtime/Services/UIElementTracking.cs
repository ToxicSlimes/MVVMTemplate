using System;
using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.AssetManagement;
using Core.Abstractions.MVVM.Elements;
using UnityEngine;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class UIElementTracking
    {
        private readonly Dictionary<Transform, List<IBindableElement>> _containerElements = new();

        internal void TrackElement(Transform container, IBindableElement element)
        {
            if (!_containerElements.TryGetValue(container, out var list))
            {
                list = new List<IBindableElement>();
                _containerElements[container] = list;
            }
            list.Add(element);
        }

        internal void UntrackElement(Transform container, IBindableElement element)
        {
            if (container == null) return;
            if (_containerElements.TryGetValue(container, out var list))
            {
                list.Remove(element);
            }
        }

        internal void ClearContainer(Transform container, IAssetProvider assetProvider)
        {
            if (container == null) return;

            if (_containerElements.TryGetValue(container, out var elements))
            {
                foreach (var element in elements.ToList())
                {
                    element?.Dispose();

                    if (element is MonoBehaviour mb && mb != null)
                    {
                        assetProvider.ReleaseInstance(mb.gameObject);
                    }
                }

                elements.Clear();
            }

            for (int i = container.childCount - 1; i >= 0; i--)
            {
                var child = container.GetChild(i);
                assetProvider.ReleaseInstance(child.gameObject);
            }
        }

        internal IReadOnlyList<TElement> GetElements<TElement>(Transform container)
            where TElement : MonoBehaviour, IBindableElement
        {
            if (container == null) return Array.Empty<TElement>();

            if (!_containerElements.TryGetValue(container, out var elements))
            {
                return Array.Empty<TElement>();
            }

            return elements.OfType<TElement>().ToList();
        }
    }
}
