using Core.Presentation.MVVM.Views;
using Core.Presentation.MVVM.ViewModels.ConnectingOverlay;
using Core.UI.Controls;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace Core.Presentation.MVVM.Views.ConnectingOverlay
{
    public class ConnectingOverlayView : PanelView<ConnectingOverlayViewModel>
    {
        private const string TitleLabel = "CONNECTING";

        [Header("Header")]
        [SerializeField] private BaseText _titleText;

        [Header("Status")]
        [SerializeField] private BaseText _statusText;
        [SerializeField] private Image _progressFill;

        [Header("Buttons")]
        [SerializeField] private BaseButton _cancelButton;

        protected override void BindPanel(ref DisposableBag disposables)
        {
            BindText(_titleText, TitleLabel);

            Bind(_statusText, ViewModel.StatusText, ref disposables);
            if (_progressFill != null)
                _progressFill.transform.parent.gameObject.SetActive(false);
            Bind(_cancelButton, ViewModel.CancelCommand, ref disposables);
        }
    }
}
