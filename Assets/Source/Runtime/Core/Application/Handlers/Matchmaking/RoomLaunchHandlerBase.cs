using System;
using System.Threading;
using Core.Abstractions.MVVM.Models.Lobby;
using Core.Network.Abstractions.Services;
using Core.Network.Abstractions.Types;
using Cysharp.Threading.Tasks;

namespace Core.Application.Handlers.Matchmaking
{
    /// <summary>
    /// Общая часть создания и входа в комнату: проверка ника, выход из лобби и старт сессии.
    /// Лобби закрывается перед стартом — просмотр комнат закончился, держать второе подключение
    /// к облаку незачем. Сцена сессии намеренно не передаётся: её грузит
    /// <see cref="Lobby.GameSceneLoadHandler"/> при переходе в фазу игры.
    /// </summary>
    public abstract class RoomLaunchHandlerBase
    {
        private const string EmptyNicknameStatus = "Enter a nickname";
        private const string MissingConfigStatus = "NetworkConfig is missing";

        private readonly INetworkRunnerController _controller;
        private readonly INetworkLobby _lobby;
        private readonly INetworkSpawner _spawner;
        private readonly INetworkSessionOptionsProvider _optionsProvider;
        private readonly ILobbyModelWriter _model;

        protected RoomLaunchHandlerBase(
            INetworkRunnerController controller,
            INetworkLobby lobby,
            INetworkSpawner spawner,
            INetworkSessionOptionsProvider optionsProvider,
            ILobbyModelWriter model)
        {
            _controller = controller;
            _lobby = lobby;
            _spawner = spawner;
            _optionsProvider = optionsProvider;
            _model = model;
        }

        protected void ReportRejected(string status) => _model.SetStatus(status, false);

        protected async UniTask<NetworkStartResult> LaunchAsync(
            NetworkMode mode,
            string sessionName,
            string nickname,
            string busyStatus,
            CancellationToken cancellationToken,
            Action<string> onStartingRoom = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(nickname))
            {
                ReportRejected(EmptyNicknameStatus);
                return NetworkStartResult.Failure(EmptyNicknameStatus, NetworkShutdownReason.InvalidArguments);
            }

            if (!_optionsProvider.TryGet(out var options))
            {
                ReportRejected(MissingConfigStatus);
                return NetworkStartResult.Failure(MissingConfigStatus, NetworkShutdownReason.IncompatibleConfiguration);
            }

            _model.SetStatus(busyStatus, true);

            long? startedGeneration = null;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _lobby.LeaveAsync();
                cancellationToken.ThrowIfCancellationRequested();

                var request = new NetworkStartRequest(
                    mode,
                    sessionName,
                    options.DefaultPlayerCount,
                    scenePath: null,
                    options.SessionVisible,
                    options.SessionOpen);

                var lobby = _model as ILobbyModel;
                if (lobby != null)
                    lobby.UnreadyRoomGeneration = _controller.SessionGeneration + 1;
                onStartingRoom?.Invoke(sessionName);
                var result = await _controller.StartAsync(request, cancellationToken);

                if (!result.IsOk)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ReportRejected(result.ErrorMessage ?? result.ShutdownReason.ToString());
                    return result;
                }

                startedGeneration = _controller.SessionGeneration;
                cancellationToken.ThrowIfCancellationRequested();
                if (!_controller.IsRunning)
                    throw new InvalidOperationException("Room connection ended before setup completed");

                if (mode == NetworkMode.Host)
                {
                    await _spawner.SpawnAsync(NetworkPrefabKeys.GameSession, cancellationToken: cancellationToken);
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (!_controller.IsRunning || _controller.SessionGeneration != startedGeneration.Value)
                    throw new InvalidOperationException("Room connection ended before setup completed");

                if (lobby != null && lobby.UnreadyRoomGeneration == startedGeneration)
                {
                    lobby.UnreadyRoomGeneration = null;
                    if (lobby.RoomSessionGeneration == startedGeneration)
                        _model.SetStatus("In room", false);
                }
                return result;
            }
            catch (Exception error)
            {
                if (startedGeneration.HasValue && _controller.SessionGeneration != startedGeneration.Value)
                    throw;

                var cancelled = error is OperationCanceledException && cancellationToken.IsCancellationRequested;
                Exception cleanupFailure = null;
                if (startedGeneration.HasValue)
                {
                    try
                    {
                        await _controller.ShutdownAsync();
                    }
                    catch (Exception shutdownError)
                    {
                        cleanupFailure = shutdownError;
                        error.Data["RoomLaunchCleanupException"] = shutdownError;
                    }
                }

                if (!startedGeneration.HasValue || _controller.SessionGeneration == startedGeneration.Value)
                {
                    try
                    {
                        ReportRejected(cleanupFailure != null
                            ? $"{error.Message} Cleanup failed: {cleanupFailure.Message}"
                            : cancelled ? "Connection cancelled" : error.Message);
                    }
                    catch (Exception resetError)
                    {
                        error.Data["RoomLaunchStatusResetException"] = resetError;
                        if (cancelled)
                            throw cleanupFailure == null
                                ? new AggregateException(error, resetError)
                                : new AggregateException(error, cleanupFailure, resetError);
                    }
                }

                if (cleanupFailure != null && cancelled)
                    throw new AggregateException(error, cleanupFailure);

                throw;
            }
        }
    }
}
