using System;
using Cysharp.Threading.Tasks;
using Core.Abstractions.MVVM.ViewModels;
using Core.Abstractions.MVVM.Views;
using Core.Mediator.Abstractions;

namespace Core.Application.Requests.Views
{
    public readonly struct ShowViewRequest<TView, TViewModel> : IRequest<bool>
        where TView : class, IView
        where TViewModel : DisposableObject
    {
        public readonly Func<bool> CanKeepView;
        public readonly ViewShowParams Parameters;
        public readonly Func<Func<bool>, UniTask> WhileShown;

        public ShowViewRequest(Func<bool> canKeepView)
            : this(canKeepView, null, null)
        {
        }

        public ShowViewRequest(Func<bool> canKeepView, ViewShowParams parameters, Func<Func<bool>, UniTask> whileShown)
        {
            CanKeepView = canKeepView;
            Parameters = parameters;
            WhileShown = whileShown;
        }
    }
}
