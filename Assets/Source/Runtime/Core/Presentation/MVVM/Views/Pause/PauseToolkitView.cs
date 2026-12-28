using Core.Presentation.MVVM.ViewModels.Pause;
using Core.UI.Toolkit;
using R3;
using UnityEngine.UIElements;

namespace Core.Presentation.MVVM.Views.Pause
{
    public class PauseToolkitView : ToolkitPanelView<PauseViewModel>
    {
        protected override void BindPanel(ref DisposableBag disposables)
        {
            if (Root == null) return;
            Bind(Root.Q<Button>("resume-button"), ViewModel.ResumeCommand, ref disposables);
            Bind(Root.Q<Button>("leave-button"), ViewModel.LeaveCommand, ref disposables);
        }
    }
}
