using System;
using Core.Abstractions.Services;
using Core.Domain.Enums;
using R3;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.UI.Toolkit.Binding
{
    public static class ToolkitBindingExtensions
    {
        public static void BindTo(this Button button, ReactiveCommand<Unit> command, ref DisposableBag bag)
        {
            if (button == null || command == null) return;

            button.clicked += OnClick;
            bag.Add(Disposable.Create(() => button.clicked -= OnClick));
            return;

            void OnClick() => command.Execute(Unit.Default);
        }

        public static void BindTo(this Label label, ReadOnlyReactiveProperty<string> property, ref DisposableBag bag)
        {
            if (label == null || property == null) return;

            property.Subscribe(label, static (value, target) => target.text = value ?? string.Empty)
                .AddTo(ref bag);
        }

        public static void BindTo(this Label label, ReadOnlyReactiveProperty<int> property, ref DisposableBag bag)
        {
            if (label == null || property == null) return;

            property.Subscribe(label, static (value, target) => target.text = value.ToString())
                .AddTo(ref bag);
        }

        public static void BindTo<T>(this Label label, ReadOnlyReactiveProperty<T> property, string format, ref DisposableBag bag)
        {
            if (label == null || property == null) return;

            property.Subscribe((label, format), static (value, state) =>
                    state.label.text = string.Format(state.format, value))
                .AddTo(ref bag);
        }

        public static void BindEnabledFrom(this Button button, ReadOnlyReactiveProperty<bool> property, ref DisposableBag bag)
        {
            if (button == null || property == null) return;

            property.Subscribe(button, static (enabled, target) => target.SetEnabled(enabled))
                .AddTo(ref bag);
        }

        public static void BindDisplay(this VisualElement element, ReadOnlyReactiveProperty<bool> property, ref DisposableBag bag)
        {
            if (element == null || property == null) return;

            property.Subscribe(element, static (visible, target) =>
                    target.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None)
                .AddTo(ref bag);
        }

        public static void BindTo(this TextField field, ReactiveProperty<string> property, ref DisposableBag bag)
            => ToolkitFieldBindings.BindValue(field, property, static value => value ?? string.Empty, ref bag);

        public static void BindTo(this Toggle toggle, ReactiveProperty<bool> property, ref DisposableBag bag)
            => ToolkitFieldBindings.BindValue(toggle, property, static value => value, ref bag);

        public static void BindTo(this Slider slider, ReactiveProperty<float> property, ref DisposableBag bag)
            => ToolkitFieldBindings.BindValue(slider, property, static value => value, ref bag);

        public static void BindTo(
            this Slider slider,
            ReactiveProperty<float> property,
            Label valueLabel,
            string format,
            ref DisposableBag bag)
        {
            slider.BindTo(property, ref bag);
            if (valueLabel == null) return;

            property.Subscribe((valueLabel, format), static (value, state) =>
                    state.valueLabel.text = string.Format(state.format, value))
                .AddTo(ref bag);
        }

        public static void BindTo(this DropdownField dropdown, ReactiveProperty<int> property, ref DisposableBag bag)
            => ToolkitFieldBindings.BindIndex(dropdown, property, ref bag);

        public static void BindToEnum<TEnum>(this DropdownField dropdown, ReactiveProperty<TEnum> property, ref DisposableBag bag)
            where TEnum : struct, Enum
            => ToolkitFieldBindings.BindEnum(dropdown, property, ref bag);

        public static void BindFill(this VisualElement fill, ReadOnlyReactiveProperty<float> property, ref DisposableBag bag)
        {
            if (fill == null || property == null) return;

            property.Subscribe(fill, static (value, target) =>
                    target.style.width = new Length(Mathf.Clamp01(value) * 100f, LengthUnit.Percent))
                .AddTo(ref bag);
        }

        public static void BindLocalized(
            this Label label,
            ILocalizationService localization,
            string table,
            string key,
            ref DisposableBag bag)
        {
            if (label == null || localization == null) return;

            void Refresh() => label.text = localization.Localize(table, key);

            BindLanguageChanges(localization, Refresh, ref bag);
        }

        public static void BindLocalized(
            this Label label,
            ILocalizationService localization,
            string table,
            string key,
            Func<object[]> argumentFactory,
            ref DisposableBag bag)
        {
            if (label == null || localization == null || argumentFactory == null) return;

            void Refresh()
            {
                var args = argumentFactory();
                label.text = args == null || args.Length == 0
                    ? localization.Localize(table, key)
                    : localization.Localize(table, key, args);
            }

            BindLanguageChanges(localization, Refresh, ref bag);
        }

        public static void BindLocalized(
            this Button button,
            ILocalizationService localization,
            string table,
            string key,
            ref DisposableBag bag)
        {
            if (button == null || localization == null) return;

            void Refresh() => button.text = localization.Localize(table, key);

            BindLanguageChanges(localization, Refresh, ref bag);
        }

        public static void BindLocalizedLabel(
            this Slider slider,
            ILocalizationService localization,
            string table,
            string key,
            ref DisposableBag bag)
        {
            if (slider == null || localization == null) return;

            void Refresh() => slider.label = localization.Localize(table, key);

            BindLanguageChanges(localization, Refresh, ref bag);
        }

        public static void BindLocalizedLabel(
            this DropdownField dropdown,
            ILocalizationService localization,
            string table,
            string key,
            ref DisposableBag bag)
        {
            if (dropdown == null || localization == null) return;

            void Refresh() => dropdown.label = localization.Localize(table, key);

            BindLanguageChanges(localization, Refresh, ref bag);
        }

        private static void BindLanguageChanges(ILocalizationService localization, Action refresh, ref DisposableBag bag)
        {
            refresh();
            Action<GameLanguage> onLanguageChanged = _ => refresh();
            localization.LanguageChanged += onLanguageChanged;
            bag.Add(Disposable.Create(() => localization.LanguageChanged -= onLanguageChanged));
        }
    }
}
