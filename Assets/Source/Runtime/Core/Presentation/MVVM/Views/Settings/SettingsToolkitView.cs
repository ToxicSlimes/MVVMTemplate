using System;
using Core.Abstractions.Services.Input;
using Core.Abstractions.Services;
using Core.Domain.Enums;
using Core.Presentation.MVVM.ViewModels.Settings;
using Core.UI.Toolkit;
using R3;
using Reflex.Attributes;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.Presentation.MVVM.Views.Settings
{
    public partial class SettingsToolkitView : ToolkitPanelView<SettingsViewModel>
    {
        [Inject] private IInputService _inputService;
        [Inject] private ILocalizationService _localizationService;

        public override bool IsPersistent => true;

        protected override void OnApplicationQuit()
        {
            base.OnApplicationQuit();
            Root?.RemoveFromHierarchy();
        }

        protected override void BindPanel(ref DisposableBag disposables)
        {
            Bind(Root?.Q<Button>("dim-button"), ViewModel.CloseCommand, ref disposables);
            Bind(Root?.Q<Button>("close-button"), ViewModel.CloseCommand, ref disposables);
            var tabs = new SettingsTabNavigation(Root, ViewModel);
            tabs.Bind(ref disposables);
            BindKeyboardNavigation(ref disposables);
            AudioTab.BindAudio(Root, ViewModel, _localizationService, ref disposables);
            VideoTab.BindVideo(Root, ViewModel, ref disposables);
            OtherTabs.BindDisplay(Root, ViewModel, ref disposables);
            OtherTabs.BindControls(Root, ViewModel, ref disposables);
            OtherTabs.BindGame(Root, ViewModel, ref disposables);
            Bind(Root?.Q<Button>("apply-button"), ViewModel.ApplyCommand, ref disposables);
            Bind(Root?.Q<Button>("reset-button"), ViewModel.ResetCommand, ref disposables);
            Bind(Root?.Q<Button>("cancel-button"), ViewModel.CancelCommand, ref disposables);
            tabs.UpdateTabVisuals(ViewModel.CurrentTab.Value);
            ApplyGeneratedBindings(ref disposables);
        }

        private void BindKeyboardNavigation(ref DisposableBag disposables)
        {
            if (_inputService == null) return;

            _inputService.OnNavigate
                .Where(this, static (_, self) => self.ViewModel.IsVisible.CurrentValue)
                .Where(static dir => Mathf.Abs(dir.x) > 0.5f)
                .ThrottleFirst(TimeSpan.FromMilliseconds(200))
                .Subscribe(this, static (dir, self) =>
                {
                    if (dir.x > 0)
                        self.ViewModel.NextTabCommand.Execute(Unit.Default);
                    else
                        self.ViewModel.PreviousTabCommand.Execute(Unit.Default);
                })
                .AddTo(ref disposables);

            _inputService.OnCancel
                .Where(this, static (_, self) => self.ViewModel.IsVisible.CurrentValue)
                .Subscribe(ViewModel.CancelCommand, static (_, cmd) => cmd.Execute(Unit.Default))
                .AddTo(ref disposables);
        }

        private sealed class SettingsTabNavigation
        {
            private readonly SettingsViewModel _model;
            private readonly Button[] _tabButtons = new Button[5];
            private readonly VisualElement[] _tabContents = new VisualElement[5];

            internal SettingsTabNavigation(VisualElement root, SettingsViewModel model)
            {
                _model = model;
                _tabButtons[0] = root?.Q<Button>("tab-audio");
                _tabButtons[1] = root?.Q<Button>("tab-video");
                _tabButtons[2] = root?.Q<Button>("tab-display");
                _tabButtons[3] = root?.Q<Button>("tab-controls");
                _tabButtons[4] = root?.Q<Button>("tab-game");

                _tabContents[0] = root?.Q<VisualElement>("content-audio");
                _tabContents[1] = root?.Q<VisualElement>("content-video");
                _tabContents[2] = root?.Q<VisualElement>("content-display");
                _tabContents[3] = root?.Q<VisualElement>("content-controls");
                _tabContents[4] = root?.Q<VisualElement>("content-game");
            }

            internal void Bind(ref DisposableBag disposables)
            {
                for (int i = 0; i < _tabButtons.Length; i++)
                {
                    if (_tabButtons[i] == null) continue;
                    var tab = (SettingsTab)i;
                    var button = _tabButtons[i];
                    void OnTabClicked() => _model.SelectTabCommand.Execute(tab);
                    button.clicked += OnTabClicked;
                    disposables.Add(Disposable.Create(() => button.clicked -= OnTabClicked));
                }

                _model.CurrentTab
                    .Subscribe(this, static (tab, self) => self.UpdateTabVisuals(tab))
                    .AddTo(ref disposables);
            }

            internal void UpdateTabVisuals(SettingsTab selectedTab)
            {
                var selectedIndex = (int)selectedTab;

                for (int i = 0; i < _tabContents.Length; i++)
                {
                    var isSelected = i == selectedIndex;
                    if (_tabContents[i] != null)
                    {
                        _tabContents[i].EnableInClassList("tab-content-active", isSelected);
                        _tabContents[i].style.display = isSelected ? DisplayStyle.Flex : DisplayStyle.None;
                    }

                    if (_tabButtons[i] != null)
                    {
                        _tabButtons[i].EnableInClassList("tab-button-active", isSelected);
                        _tabButtons[i].EnableInClassList("btn-primary", isSelected);
                        _tabButtons[i].EnableInClassList("btn-outline", !isSelected);
                    }
                }
            }

        }
    }
}
