using System;
using System.Collections.Generic;
using System.Threading;
using Core.Application.Notifications.Network;
using Core.Mediator.Abstractions;
using Core.Network.Abstractions.Services;
using Core.Network.Abstractions.Types;
using Core.Network.FusionAdapter.Callbacks;
using Core.Network.FusionAdapter.Mapping;
using Core.Network.FusionAdapter.Spawning;
using Cysharp.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using Reflex.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using ILogger = Core.Abstractions.Services.ILogger;

namespace Core.Network.FusionAdapter.Runner
{
    public sealed class FusionRunnerController : FusionCallbacksBase, INetworkRunnerController, INetworkRunnerAccessor
    {
        private const string RunnerObjectName = "NetworkRunner";

        private readonly Container _container;
        private readonly IMediator _mediator;
        private readonly ILogger _logger;
        private readonly List<NetworkPlayerId> _activePlayers = new();
        private readonly List<INetworkRunnerCallbacks> _pendingCallbacks = new();

        private GameObject _runnerObject;
        private NetworkRunner _runner;
        private UniTaskCompletionSource _shutdownCompletion;
        private NetworkSceneManagerDefault _sceneManager;
        private ReflexNetworkObjectProvider _objectProvider;
        private Func<byte[], bool> _acceptConnection;
        private Action<NetworkPlayerId, byte[]> _playerConnected;
        private bool _disposed;
        private bool _isStarting;
        private bool _generationValid;
        private bool _shutdownFailed;
        public long SessionGeneration { get; private set; }

        public FusionRunnerController(Container container, IMediator mediator, ILogger logger)
        {
            _container = container;
            _mediator = mediator;
            _logger = logger;
        }

        public NetworkRunner Runner => _runner;

        public bool IsRunning => _generationValid && _runner != null && _runner.IsRunning;

        public NetworkMode Mode => IsRunning ? _runner.GameMode.ToCore() : NetworkMode.None;

        public NetworkPlayerId LocalPlayer => IsRunning ? _runner.LocalPlayer.ToCore() : NetworkPlayerId.None;

        public IReadOnlyList<NetworkPlayerId> ActivePlayers => _activePlayers;

        public NetworkSessionInfo Session => IsRunning ? _runner.SessionInfo.ToCore() : NetworkSessionInfo.Empty;

        public bool IsStateAuthority => IsRunning && (_runner.IsServer || _runner.IsSharedModeMasterClient);

        public void RegisterCallbacks(INetworkRunnerCallbacks callbacks)
        {
            if (callbacks == null)
            {
                throw new ArgumentNullException(nameof(callbacks));
            }

            if (_pendingCallbacks.Contains(callbacks))
            {
                return;
            }

            _pendingCallbacks.Add(callbacks);

            if (IsRunning)
            {
                _runner.AddCallbacks(callbacks);
            }
        }

        public void Start(NetworkStartRequest request, Action<NetworkStartResult> onCompleted = null)
        {
            ThrowIfCannotStart();
            StartDetachedAsync(request, onCompleted).Forget();
        }

        public async UniTask<NetworkStartResult> StartAsync(NetworkStartRequest request, CancellationToken cancellationToken = default)
        {
            ThrowIfCannotStart();
            cancellationToken.ThrowIfCancellationRequested();

            _isStarting = true;

            try
            {
                if (_shutdownFailed)
                {
                    await ShutdownAsync();
                    cancellationToken.ThrowIfCancellationRequested();
                    ThrowIfDisposed();
                }
                NetworkStartResult result;
                NetworkRunner origin;
                try
                {
                    CreateRunnerObject();
                    origin = _runner;
                    var args = BuildStartGameArgs(request, cancellationToken);
                    _acceptConnection = request.AcceptConnection;
                    _playerConnected = request.PlayerConnected;
                    result = (await origin.StartGame(args)).ToCore();
                }
                catch (Exception error)
                {
                    if (IsRunning)
                    {
                        try { await ShutdownAsync(); }
                        catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                    }
                    else
                    {
                        DestroyRunnerObject();
                    }
                    throw;
                }

                if (!result.IsOk)
                {
                    if (result.ShutdownReason == NetworkShutdownReason.OperationCanceled && cancellationToken.IsCancellationRequested)
                        _logger.Info("[Network] Старт сессии отменён: {0} ({1})", result.ShutdownReason, result.ErrorMessage);
                    else
                        _logger.Error("[Network] Старт сессии провален: {0} ({1})", result.ShutdownReason, result.ErrorMessage);
                    DestroyRunnerObject();
                    return result;
                }

                try
                {
                    _logger.Info("[Network] Сессия запущена: режим {0}, сессия '{1}'", Mode, Session.Name);
                    cancellationToken.ThrowIfCancellationRequested();
                    RebuildActivePlayers();
                    await _mediator.Publish(new NetworkConnectedNotification(Session), cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!ReferenceEquals(origin, _runner) || !IsRunning)
                        throw new InvalidOperationException("Room connection ended during startup");
                    return result;
                }
                catch (Exception error)
                {
                    if (ReferenceEquals(origin, _runner) && IsRunning)
                    {
                        try { await ShutdownAsync(); }
                        catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                    }
                    throw;
                }
            }
            finally
            {
                _isStarting = false;
            }
        }

        public void Shutdown()
        {
            if (!IsRunning) return;
            var shutdown = BeginShutdown(releaseImmediately: true);
            if (shutdown.Status.IsCompleted()) shutdown.GetAwaiter().GetResult();
            else shutdown.Forget();
        }

        public UniTask ShutdownAsync(CancellationToken cancellationToken = default)
        {
            if (_shutdownCompletion != null)
                return _shutdownCompletion.Task.AttachExternalCancellation(cancellationToken);
            if (!IsRunning)
            {
                if (!_shutdownFailed) return UniTask.CompletedTask;
                if (_runner == null || !_runner.IsRunning)
                {
                    DestroyRunnerObject();
                    _activePlayers.Clear();
                    return UniTask.CompletedTask;
                }
            }
            return BeginShutdown(releaseImmediately: false).AttachExternalCancellation(cancellationToken);
        }

        private UniTask BeginShutdown(bool releaseImmediately)
        {
            var completion = new UniTaskCompletionSource();
            _shutdownCompletion = completion;
            CompleteShutdownAsync(_runner, completion, releaseImmediately).Forget();
            return completion.Task;
        }

        private async UniTask CompleteShutdownAsync(NetworkRunner runner, UniTaskCompletionSource completion, bool releaseImmediately)
        {
            Exception failure = null;
            try
            {
                if (!releaseImmediately && IsRunning && runner.GameMode == GameMode.Shared && runner.IsSharedModeMasterClient)
                    await _mediator.Publish(new NetworkBeforeShutdownNotification());
                if (!ReferenceEquals(runner, _runner))
                    throw new InvalidOperationException("Runner changed during shutdown.");
                InvalidateGeneration();
                var shutdown = runner.Shutdown();
                if (releaseImmediately && ReferenceEquals(runner, _runner))
                {
                    ReleaseRunnerReferences();
                    _activePlayers.Clear();
                }

                await shutdown.AsUniTask();
                if (ReferenceEquals(runner, _runner))
                {
                    DestroyRunnerObject();
                    _activePlayers.Clear();
                }
            }
            catch (Exception error)
            {
                if (!_generationValid && ReferenceEquals(runner, _runner))
                    _shutdownFailed = true;
                failure = error;
            }
            finally
            {
                _shutdownCompletion = null;
            }

            if (failure != null) completion.TrySetException(failure);
            else completion.TrySetResult();
        }

        public void LoadNetworkScene(string scenePath)
        {
            ValidateSceneLoad(scenePath);
            _runner.LoadScene(scenePath);
        }

        public async UniTask LoadNetworkSceneAsync(string scenePath, CancellationToken cancellationToken = default)
        {
            ValidateSceneLoad(scenePath);
            cancellationToken.ThrowIfCancellationRequested();
            await _runner.LoadScene(scenePath);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DestroyRunnerObject();
            _pendingCallbacks.Clear();
            _activePlayers.Clear();
        }

        protected override void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
        {
            if (!ReferenceEquals(runner, _runner) || !_generationValid)
            {
                request.Refuse();
                return;
            }

            var acceptConnection = _acceptConnection;
            if (acceptConnection == null) return;

            request.Refuse();
            try
            {
                if (acceptConnection(token) && ReferenceEquals(runner, _runner) && _generationValid) request.Accept();
            }
            catch (Exception)
            {
                _logger.Warn("[Network] Проверка допуска подключения завершилась ошибкой.");
            }
        }

        protected override void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
        {
            if (runner == null || !ReferenceEquals(runner, _runner) || !_generationValid) return;
            var id = player.ToCore();
            if (runner.IsServer && _playerConnected is { } playerConnected)
            {
                try
                {
                    playerConnected(id, runner.GetPlayerConnectionToken(player));
                }
                catch (Exception)
                {
                    if (runner != null && ReferenceEquals(runner, _runner) && _generationValid && player != runner.LocalPlayer)
                        runner.Disconnect(player);
                    _logger.Warn("[Network] Обработка подключения игрока завершилась ошибкой.");
                    return;
                }
            }

            if (!ReferenceEquals(runner, _runner) || !_generationValid) return;
            RebuildActivePlayers();
            _mediator.Publish(new NetworkPlayerJoinedNotification(id, player == runner.LocalPlayer, SessionGeneration)).Forget();
        }

        protected override void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
        {
            if (runner == null || !ReferenceEquals(runner, _runner)) return;
            RebuildActivePlayers();
            _mediator.Publish(new NetworkPlayerLeftNotification(player.ToCore())).Forget();
        }

        protected override void OnConnectedToServer(NetworkRunner runner)
        {
            if (runner == null || !ReferenceEquals(runner, _runner) || !_generationValid) return;
            _mediator.Publish(new NetworkConnectedNotification(runner.SessionInfo.ToCore())).Forget();
        }

        protected override void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            if (runner == null || !ReferenceEquals(runner, _runner)) return;
            _logger.Warn("[Network] Отключение от сервера: {0}", reason);
            if (!ReferenceEquals(runner, _runner)) return;
            _mediator.Publish(new NetworkDisconnectedNotification(reason.ToCore())).Forget();
        }

        protected override void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
        {
            if (runner == null || !ReferenceEquals(runner, _runner)) return;
            _logger.Error("[Network] Подключение не удалось: {0} ({1})", reason, remoteAddress);
            if (!ReferenceEquals(runner, _runner)) return;
            _mediator.Publish(new NetworkConnectFailedNotification(reason.ToCore(), remoteAddress.ToString())).Forget();
        }

        protected override void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
        {
            if (runner == null || !ReferenceEquals(runner, _runner)) return;
            InvalidateGeneration();
            _activePlayers.Clear();
            _logger.Info("[Network] Сессия остановлена: {0}", shutdownReason);
            if (!ReferenceEquals(runner, _runner)) return;
            _mediator.Publish(new NetworkShutdownNotification(shutdownReason.ToCore())).Forget();
        }

        protected override void OnSceneLoadDone(NetworkRunner runner)
        {
            if (runner == null || !ReferenceEquals(runner, _runner) || !_generationValid) return;
            _objectProvider.InjectSceneObjects();
            if (!ReferenceEquals(runner, _runner) || !_generationValid) return;
            _mediator.Publish(new NetworkSceneLoadDoneNotification()).Forget();
        }

        protected override void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
        {
            if (runner == null || !ReferenceEquals(runner, _runner)) return;
            _logger.Warn("[Network] Миграция хоста");
            if (!ReferenceEquals(runner, _runner)) return;
            _mediator.Publish(new NetworkHostMigrationNotification()).Forget();
        }

        private StartGameArgs BuildStartGameArgs(NetworkStartRequest request, CancellationToken cancellationToken)
        {
            var args = new StartGameArgs
            {
                GameMode = request.Mode.ToFusion(),
                SessionName = request.SessionName,
                SceneManager = _sceneManager,
                ObjectProvider = _objectProvider,
                IsVisible = request.IsVisible,
                IsOpen = request.IsOpen,
                ConnectionToken = request.ConnectionToken,
                EnableClientSessionCreation = request.EnableClientSessionCreation,
                StartGameCancellationToken = cancellationToken
            };

            if (request.PlayerCount > 0)
            {
                args.PlayerCount = request.PlayerCount;
            }

            if (!string.IsNullOrEmpty(request.ScenePath))
            {
                var sceneRef = _sceneManager.GetSceneRef(request.ScenePath);
                if (!sceneRef.IsValid)
                {
                    throw new ArgumentException(
                        $"Сцена '{request.ScenePath}' не найдена в Build Settings", nameof(request));
                }

                var sceneInfo = new NetworkSceneInfo();
                sceneInfo.AddSceneRef(sceneRef, LoadSceneMode.Additive);
                args.Scene = sceneInfo;
            }

            return args;
        }

        /// <summary>
        /// Источник ввода резолвится здесь, а не лежит зависимостью конструктора: он сам
        /// принимает <see cref="INetworkRunnerAccessor"/>, то есть этот же объект, и пара
        /// замкнулась бы. Резолв обязателен — контейнер создаёт синглтоны лениво, а подписка
        /// на <c>OnInput</c> происходит в конструкторе источника. Без обращения источник
        /// не рождается, Fusion шлёт пустой ввод, и игрок стоит на месте.
        /// </summary>
        private void CreateRunnerObject()
        {
            _runnerObject = new GameObject(RunnerObjectName);
            UnityEngine.Object.DontDestroyOnLoad(_runnerObject);

            _runner = _runnerObject.AddComponent<NetworkRunner>();
            SessionGeneration++;
            _generationValid = true;
            _runner.ProvideInput = true;

            _sceneManager = _runnerObject.AddComponent<NetworkSceneManagerDefault>();

            _objectProvider = _runnerObject.AddComponent<ReflexNetworkObjectProvider>();
            _objectProvider.SetContainer(_container);

            _container.Resolve<INetworkInputSource>();

            var generation = SessionGeneration;
            _runnerObject.AddComponent<NetworkTickRelay>().Bind(_container.Resolve<NetworkTickSource>(),
                () => _generationValid && SessionGeneration == generation);

            _runner.AddCallbacks(this);
            for (var i = 0; i < _pendingCallbacks.Count; i++)
            {
                _runner.AddCallbacks(_pendingCallbacks[i]);
            }
        }

        private void DestroyRunnerObject()
        {
            if (_runnerObject != null)
            {
                UnityEngine.Object.Destroy(_runnerObject);
            }

            ReleaseRunnerReferences();
        }

        private void ReleaseRunnerReferences()
        {
            InvalidateGeneration();
            _shutdownFailed = false;
            _runnerObject = null;
            _runner = null;
            _sceneManager = null;
            _objectProvider = null;
        }

        private void InvalidateGeneration()
        {
            if (!_generationValid) return;
            _generationValid = false;
            _acceptConnection = null;
            _playerConnected = null;
        }

        private void ValidateSceneLoad(string scenePath)
        {
            ThrowIfDisposed();

            if (!IsRunning)
            {
                throw new InvalidOperationException("Сетевая сцена не может быть загружена: сессия не запущена");
            }

            if (!IsStateAuthority)
            {
                throw new InvalidOperationException("Сетевую сцену грузит только state authority");
            }

            if (string.IsNullOrEmpty(scenePath))
            {
                throw new ArgumentException("Путь сцены пуст", nameof(scenePath));
            }
        }

        private async UniTaskVoid StartDetachedAsync(NetworkStartRequest request, Action<NetworkStartResult> onCompleted)
        {
            var result = await StartAsync(request);
            onCompleted?.Invoke(result);
        }

        private void RebuildActivePlayers()
        {
            _activePlayers.Clear();

            if (!IsRunning)
            {
                return;
            }

            foreach (var player in _runner.ActivePlayers)
            {
                _activePlayers.Add(player.ToCore());
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(FusionRunnerController));
            }
        }

        /// <remarks>
        /// Одной проверки <see cref="IsRunning"/> мало: между ней и концом <c>StartGame</c> проходят
        /// секунды, и всё это время раннер ещё не запущен. Второй вызов в этом окне — а его даёт
        /// обычный двойной клик по кнопке входа — проходил проверку и создавал второй раннер:
        /// первый оставался жить сам по себе, и в комнату входили два игрока с одного клиента.
        /// </remarks>
        private void ThrowIfCannotStart()
        {
            ThrowIfDisposed();

            if (_shutdownCompletion != null)
                throw new InvalidOperationException("Предыдущая сессия ещё останавливается.");

            if (_isStarting)
            {
                throw new InvalidOperationException(
                    "Сессия уже запускается. Дождись результата предыдущего старта.");
            }

            if (!_shutdownFailed && _runner != null && _runner.IsRunning)
            {
                throw new InvalidOperationException(
                    $"Сессия уже запущена в режиме {_runner.GameMode.ToCore()}. Вызови {nameof(ShutdownAsync)} перед повторным стартом.");
            }
        }
    }
}
