using System;
using Fusion;

namespace Core.Network.FusionAdapter.Runner
{
    public sealed class NetworkTickRelay : SimulationBehaviour
    {
        private NetworkTickSource _source;
        private Func<bool> _isCurrent;

        public void Bind(NetworkTickSource source) => Bind(source, null);

        internal void Bind(NetworkTickSource source, Func<bool> isCurrent)
        {
            _source = source;
            _isCurrent = isCurrent;
        }

        public override void FixedUpdateNetwork()
        {
            if (_isCurrent?.Invoke() == false) return;
            var runner = Runner;
            if (runner != null && runner.IsForward) _source.Raise(runner.DeltaTime);
        }
    }
}
