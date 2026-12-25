using Core.Abstractions.MVVM.Models.Lobby;
using Core.Mediator.Abstractions;
using Core.Network.FusionAdapter.Player;
using Fusion;
using Reflex.Attributes;

namespace Core.Network.FusionAdapter.Session
{
    public sealed class NetworkPlayer : NetworkBehaviour
    {
        [Networked] public NetworkString<_16> Nickname { get; set; }
        [Networked] public bool IsReady { get; set; }
        [Networked] public bool IsHost { get; set; }
        [Networked] public int ColorIndex { get; set; }
        [Networked] public int BotNumber { get; set; }
        [Networked] public PlayerRef SharedOwner { get; set; }

        public PlayerRef Owner => BotNumber == BotIdentity.NoBot
            ? (InShared ? SharedOwner : Object.InputAuthority)
            : BotIdentity.FromNumber(BotNumber);

        public bool IsBot => BotNumber != BotIdentity.NoBot;
        public bool IsLocalOwner => Object != null && Object.IsValid && (InShared
            ? IsSharedOwner(Runner.LocalPlayer)
            : HasInputAuthority);

        private bool InShared => Runner.GameMode == GameMode.Shared;

        public bool IsSharedOwner(PlayerRef source) => InShared && !IsBot && SharedOwner.IsRealPlayer && source == SharedOwner;

        [Inject] private NetworkPlayerRegistry _registry;
        [Inject] private ILobbyModel _lobby;

        private ChangeDetector _changes;

        public override void Spawned()
        {
            Runner.MakeDontDestroyOnLoad(gameObject);

            _changes = GetChangeDetector(ChangeDetector.Source.SnapshotFrom, false);

            if (HasStateAuthority)
            {
                ColorIndex = _registry.Count;
                IsHost = !IsBot && Owner == Runner.LocalPlayer;
            }

            _registry.Add(this);

            if (IsLocalOwner)
            {
                SetNickname(_lobby.Nickname);
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!InShared || !HasStateAuthority || !Runner.IsSharedModeMasterClient || IsBot || !SharedOwner.IsRealPlayer)
                return;

            if (!Runner.IsPlayerValid(SharedOwner))
            {
                Runner.Despawn(Object);
                return;
            }

            var isHost = SharedOwner == Runner.LocalPlayer;
            if (IsHost != isHost) IsHost = isHost;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            _registry.Remove(this);
        }

        public override void Render()
        {
            foreach (var _ in _changes.DetectChanges(this, true))
            {
                _registry.NotifyChanged();
                return;
            }
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RpcSetNickname(NetworkString<_16> nickname)
        {
            if (!InShared) Nickname = nickname;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RpcSetReady(bool isReady)
        {
            if (!InShared) IsReady = isReady;
        }

        public void SetNickname(NetworkString<_16> nickname)
        {
            if (!IsLocalOwner) return;
            if (!InShared) RpcSetNickname(nickname);
            else if (HasStateAuthority) Nickname = nickname;
            else RpcSetSharedNickname(nickname);
        }

        public void SetReady(bool isReady)
        {
            if (!IsLocalOwner) return;
            if (!InShared) RpcSetReady(isReady);
            else if (HasStateAuthority) IsReady = isReady;
            else RpcSetSharedReady(isReady);
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RpcSetSharedNickname(NetworkString<_16> nickname, RpcInfo info = default)
        {
            if (IsSharedOwner(info.Source)) Nickname = nickname;
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RpcSetSharedReady(bool isReady, RpcInfo info = default)
        {
            if (IsSharedOwner(info.Source)) IsReady = isReady;
        }
    }
}
