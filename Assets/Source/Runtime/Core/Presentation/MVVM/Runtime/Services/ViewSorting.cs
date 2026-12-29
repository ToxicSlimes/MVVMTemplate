using System.Collections.Generic;
using System.Linq;
using Core.Abstractions.MVVM.Views;
using UnityEngine;
using UnityEngine.UI;

namespace Core.Presentation.MVVM.Services
{
    internal sealed class ViewSorting
    {
        private readonly Dictionary<IView, int> _viewSortingOrders = new();
        private readonly object _sync;
        private readonly ViewNavigationState _state;
        private int _currentMaxSortingOrder;

        internal ViewSorting(object sync, ViewNavigationState state)
        {
            _sync = sync;
            _state = state;
        }

        internal void AssignSortingOrder(IView view, int generation)
        {
            _state.ThrowIfCleared(generation);
            if (view is not Component component) return;
            var stamp = _state.Stamp(view);

            var uiDocument = component.GetComponent<UnityEngine.UIElements.UIDocument>();
            if (uiDocument != null)
            {
                uiDocument.sortingOrder = ReserveOrder(view);
                return;
            }

#if UNITY_6000_5_OR_NEWER
            var panelRenderer = component.GetComponent<UnityEngine.UIElements.PanelRenderer>();
            if (panelRenderer != null)
            {
                panelRenderer.sortingOrder = ReserveOrder(view);
                return;
            }
#endif

            var canvas = component.GetComponent<UnityEngine.Canvas>();
            if (canvas == null)
            {
                canvas = component.gameObject.AddComponent<UnityEngine.Canvas>();
                _state.ThrowIfSuperseded(view, generation, stamp);
                component.gameObject.AddComponent<GraphicRaycaster>();
            }

            _state.ThrowIfSuperseded(view, generation, stamp);
            var order = ReserveOrder(view);
            canvas.overrideSorting = true;
            _state.ThrowIfSuperseded(view, generation, stamp);
            canvas.sortingOrder = order;
        }

        private int ReserveOrder(IView view)
        {
            lock (_sync)
            {
                return _viewSortingOrders[view] = ++_currentMaxSortingOrder;
            }
        }

        internal void Clear()
        {
            lock (_sync)
            {
                _viewSortingOrders.Clear();
                _currentMaxSortingOrder = 0;
            }
        }

        internal void ReleaseSortingOrder(IView view)
        {
            lock (_sync)
            {
                _viewSortingOrders.Remove(view);

                if (_viewSortingOrders.Count == 0)
                {
                    _currentMaxSortingOrder = 0;
                }
                else
                {
                    _currentMaxSortingOrder = _viewSortingOrders.Values.Max();
                }
            }
        }
    }
}
