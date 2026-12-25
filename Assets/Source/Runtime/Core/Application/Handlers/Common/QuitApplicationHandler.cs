using System.Threading;
using Core.Application.Commands.Common;
using Core.Mediator.Abstractions;
using Core.Mediator.Handlers;
using Cysharp.Threading.Tasks;

namespace Core.Application.Handlers.Common
{
    public sealed class QuitApplicationHandler : IRequestHandler<QuitApplicationCommand, Nothing>
    {
        public UniTask<Nothing> Handle(QuitApplicationCommand request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            UnityEngine.Application.Quit();
#endif
            return UniTask.FromResult(Nothing.Value);
        }
    }
}
