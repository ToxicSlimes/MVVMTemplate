using System;
using System.Collections.Generic;
using R3;
using UnityEngine.UIElements;

namespace Core.UI.Toolkit.Binding
{
    internal static class ToolkitFieldBindings
    {
        internal static void BindValue<T>(BaseField<T> field, ReactiveProperty<T> property, Func<T, T> displayValue, ref DisposableBag bag)
        {
            if (field == null || property == null) return;

            field.SetValueWithoutNotify(displayValue(property.Value));

            void OnChanged(ChangeEvent<T> evt) => property.Value = evt.newValue;
            field.RegisterValueChangedCallback(OnChanged);
            bag.Add(Disposable.Create(() => field.UnregisterValueChangedCallback(OnChanged)));

            property.Subscribe((field, displayValue), static (value, state) =>
                    state.field.SetValueWithoutNotify(state.displayValue(value)))
                .AddTo(ref bag);
        }

        internal static void BindIndex(DropdownField dropdown, ReactiveProperty<int> property, ref DisposableBag bag)
        {
            if (dropdown == null || property == null) return;

            dropdown.index = property.Value;

            void OnChanged(ChangeEvent<string> evt)
            {
                var index = dropdown.choices.IndexOf(evt.newValue);
                if (index >= 0)
                    property.Value = index;
            }

            dropdown.RegisterValueChangedCallback(OnChanged);
            bag.Add(Disposable.Create(() => dropdown.UnregisterValueChangedCallback(OnChanged)));

            property.Subscribe(dropdown, static (value, target) =>
            {
                if (value >= 0 && value < target.choices.Count)
                    target.index = value;
            }).AddTo(ref bag);
        }

        internal static void BindEnum<TEnum>(DropdownField dropdown, ReactiveProperty<TEnum> property, ref DisposableBag bag)
            where TEnum : struct, Enum
        {
            if (dropdown == null || property == null) return;

            dropdown.choices = new List<string>(Enum.GetNames(typeof(TEnum)));
            dropdown.index = Convert.ToInt32(property.Value);

            void OnChanged(ChangeEvent<string> evt)
            {
                var index = dropdown.choices.IndexOf(evt.newValue);
                if (index >= 0 && Enum.IsDefined(typeof(TEnum), index))
                    property.Value = (TEnum)Enum.ToObject(typeof(TEnum), index);
            }

            dropdown.RegisterValueChangedCallback(OnChanged);
            bag.Add(Disposable.Create(() => dropdown.UnregisterValueChangedCallback(OnChanged)));

            property.Subscribe(dropdown, static (value, target) => target.index = Convert.ToInt32(value))
                .AddTo(ref bag);
        }
    }
}
