using System;
using System.Collections.Generic;
using System.Threading;
using Core.Application.Notifications.Network;
using Core.Mediator.Abstractions;
using Core.Network.Abstractions.Services;
using Core.Network.Abstractions.Types;
using Core.Network.FusionAdapter.Callbacks;
using Core.Network.FusionAdapter.Mapping;
using Core.Network.FusionAdapter.Messaging;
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
        private const int SharedTickRate = 32;

        private readonly FusionRunnerStart _start;
        private readonly FusionRunnerShutdown _shutdown;
        private readonly FusionRunnerLifecycle _lifecycle;
        private readonly FusionRunnerCallbacks _callbacks;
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
            _start = new FusionRunnerStart(this);
            _shutdown = new FusionRunnerShutdown(this);
            _lifecycle = new FusionRunnerLifecycle(this);
            _callbacks = new FusionRunnerCallbacks(this);
        }

        public NetworkRunner Runner => _runner;

        public bool IsRunning => _generationValid && _runner != null && _runner.IsRunning;

        public NetworkMode Mode => IsRunning ? _runner.GameMode.ToCore() : NetworkMode.None;

        public NetworkPlayerId LocalPlayer => IsRunning ? _runner.LocalPlayer.ToCore() : NetworkPlayerId.None;

        public IReadOnlyList<NetworkPlayerId> ActivePlayers => _activePlayers;

        public NetworkSessionInfo Session => IsRunning ? _runner.SessionInfo.ToCore() : NetworkSessionInfo.Empty;

        public bool IsStateAuthority => IsRunning && (_runner.IsServer || _runner.IsSharedModeMasterClient);

        public void Start(NetworkStartRequest request, Action<NetworkStartResult> onCompleted = null) =>
            _start.Start(request, onCompleted);

        public UniTask<NetworkStartResult> StartAsync(NetworkStartRequest request, CancellationToken cancellationToken = default) =>
            _start.StartAsync(request, cancellationToken);

        public void Shutdown() =>
            _shutdown.Shutdown();

        public UniTask ShutdownAsync(CancellationToken cancellationToken = default) =>
            _shutdown.ShutdownAsync(cancellationToken);

        private UniTask CompleteShutdownAsync(NetworkRunner runner, UniTaskCompletionSource completion, bool releaseImmediately) =>
            _shutdown.CompleteShutdownAsync(runner, completion, releaseImmediately);

        public void RegisterCallbacks(INetworkRunnerCallbacks callbacks) =>
            _lifecycle.RegisterCallbacks(callbacks);

        public void LoadNetworkScene(string scenePath) =>
            _lifecycle.LoadNetworkScene(scenePath);

        public UniTask LoadNetworkSceneAsync(string scenePath, CancellationToken cancellationToken = default) =>
            _lifecycle.LoadNetworkSceneAsync(scenePath, cancellationToken);

        public void Dispose() =>
            _lifecycle.Dispose();

        protected override void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) =>
            _callbacks.OnConnectRequest(runner, request, token);

        protected override void OnPlayerJoined(NetworkRunner runner, PlayerRef player) =>
            _callbacks.OnPlayerJoined(runner, player);

        protected override void OnPlayerLeft(NetworkRunner runner, PlayerRef player) =>
            _callbacks.OnPlayerLeft(runner, player);

        protected override void OnConnectedToServer(NetworkRunner runner) =>
            _callbacks.OnConnectedToServer(runner);

        protected override void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) =>
            _callbacks.OnDisconnectedFromServer(runner, reason);

        protected override void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) =>
            _callbacks.OnConnectFailed(runner, remoteAddress, reason);

        protected override void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason) =>
            _callbacks.OnShutdown(runner, shutdownReason);

        protected override void OnSceneLoadDone(NetworkRunner runner) =>
            _callbacks.OnSceneLoadDone(runner);

        protected override void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) =>
            _callbacks.OnHostMigration(runner, hostMigrationToken);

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

        private sealed class FusionRunnerStart
        {
            private readonly FusionRunnerController _owner;

            public FusionRunnerStart(FusionRunnerController owner) => _owner = owner;

            public void Start(NetworkStartRequest request, Action<NetworkStartResult> onCompleted = null)
            {
                _owner.ThrowIfCannotStart();
                StartDetachedAsync(request, onCompleted).Forget();
            }

            public async UniTask<NetworkStartResult> StartAsync(NetworkStartRequest request, CancellationToken cancellationToken = default)
            {
                _owner.ThrowIfCannotStart();
                cancellationToken.ThrowIfCancellationRequested();

                _owner._isStarting = true;

                try
                {
                    if (_owner._shutdownFailed)
                    {
                        await _owner.ShutdownAsync();
                        cancellationToken.ThrowIfCancellationRequested();
                        _owner.ThrowIfDisposed();
                    }
                    NetworkStartResult result;
                    NetworkRunner origin;
                    try
                    {
                        _owner._lifecycle.CreateRunnerObject(request.Mode);
                        origin = _owner._runner;
                        var args = BuildStartGameArgs(request, cancellationToken);
                        _owner._acceptConnection = request.AcceptConnection;
                        _owner._playerConnected = request.PlayerConnected;
                        result = (await origin.StartGame(args)).ToCore();
                        if (result.IsOk && request.Mode == NetworkMode.Shared) origin.ReliableDataSendRate = origin.TickRate;
                    }
                    catch (Exception error)
                    {
                        if (_owner.IsRunning)
                        {
                            try { await _owner.ShutdownAsync(); }
                            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                        }
                        else
                        {
                            _owner._lifecycle.DestroyRunnerObject();
                        }
                        throw;
                    }

                    if (!result.IsOk)
                    {
                        if (result.ShutdownReason == NetworkShutdownReason.OperationCanceled && cancellationToken.IsCancellationRequested)
                            _owner._logger.Info("[Network] Старт сессии отменён: {0} ({1})", result.ShutdownReason, result.ErrorMessage);
                        else
                            _owner._logger.Error("[Network] Старт сессии провален: {0} ({1})", result.ShutdownReason, result.ErrorMessage);
                        _owner._lifecycle.DestroyRunnerObject();
                        return result;
                    }

                    try
                    {
                        _owner._logger.Info("[Network] Сессия запущена: режим {0}, сессия '{1}'", _owner.Mode, _owner.Session.Name);
                        cancellationToken.ThrowIfCancellationRequested();
                        _owner._lifecycle.RebuildActivePlayers();
                        await _owner._mediator.Publish(new NetworkConnectedNotification(_owner.Session), cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!ReferenceEquals(origin, _owner._runner) || !_owner.IsRunning)
                            throw new InvalidOperationException("Room connection ended during startup");
                        return result;
                    }
                    catch (Exception error)
                    {
                        if (ReferenceEquals(origin, _owner._runner) && _owner.IsRunning)
                        {
                            try { await _owner.ShutdownAsync(); }
                            catch (Exception cleanup) { throw new AggregateException(error, cleanup); }
                        }
                        throw;
                    }
                }
                finally
                {
                    _owner._isStarting = false;
                }
            }

            private static NetworkProjectConfig BuildSharedConfig()
            {
                var source = NetworkProjectConfig.Global;
                var config = JsonUtility.FromJson<NetworkProjectConfig>(JsonUtility.ToJson(source));
                config.PrefabTable = source.PrefabTable;
                config.Simulation.TickRateSelection = new TickRate.Selection
                {
                    Client = SharedTickRate, ClientSendInterval = 1, ServerTickInterval = 1, ServerSendInterval = 1
                };
                return config;
            }

            private StartGameArgs BuildStartGameArgs(NetworkStartRequest request, CancellationToken cancellationToken)
            {
                var args = new StartGameArgs
                {
                    GameMode = request.Mode.ToFusion(),
                    SessionName = request.SessionName,
                    SceneManager = _owner._sceneManager,
                    ObjectProvider = _owner._objectProvider,
                    IsVisible = request.IsVisible,
                    IsOpen = request.IsOpen,
                    ConnectionToken = request.ConnectionToken,
                    EnableClientSessionCreation = request.EnableClientSessionCreation,
                    StartGameCancellationToken = cancellationToken
                };

                if (request.Mode == NetworkMode.Shared) args.Config = BuildSharedConfig();

                if (request.PlayerCount > 0)
                {
                    args.PlayerCount = request.PlayerCount;
                }

                if (!string.IsNullOrEmpty(request.ScenePath))
                {
                    var sceneRef = _owner._sceneManager.GetSceneRef(request.ScenePath);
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

            private async UniTaskVoid StartDetachedAsync(NetworkStartRequest request, Action<NetworkStartResult> onCompleted)
            {
                var result = await StartAsync(request);
                onCompleted?.Invoke(result);
            }
        }

        private sealed class FusionRunnerShutdown
        {
            private readonly FusionRunnerController _owner;

            public FusionRunnerShutdown(FusionRunnerController owner) => _owner = owner;

            public void Shutdown()
            {
                if (!_owner.IsRunning) return;
                var shutdown = BeginShutdown(releaseImmediately: true);
                if (shutdown.Status.IsCompleted()) shutdown.GetAwaiter().GetResult();
                else shutdown.Forget();
            }

            public UniTask ShutdownAsync(CancellationToken cancellationToken = default)
            {
                if (_owner._shutdownCompletion != null)
                    return _owner._shutdownCompletion.Task.AttachExternalCancellation(cancellationToken);
                if (!_owner.IsRunning)
                {
                    if (!_owner._shutdownFailed) return UniTask.CompletedTask;
                    if (_owner._runner == null || !_owner._runner.IsRunning)
                    {
                        _owner._lifecycle.DestroyRunnerObject();
                        _owner._activePlayers.Clear();
                        return UniTask.CompletedTask;
                    }
                }
                return BeginShutdown(releaseImmediately: false).AttachExternalCancellation(cancellationToken);
            }

            private UniTask BeginShutdown(bool releaseImmediately)
            {
                var completion = new UniTaskCompletionSource();
                _owner._shutdownCompletion = completion;
                _owner.CompleteShutdownAsync(_owner._runner, completion, releaseImmediately).Forget();
                return completion.Task;
            }

            public async UniTask CompleteShutdownAsync(NetworkRunner runner, UniTaskCompletionSource completion, bool releaseImmediately)
            {
                Exception failure = null;
                try
                {
                    if (!releaseImmediately && _owner.IsRunning && runner.GameMode == GameMode.Shared && runner.IsSharedModeMasterClient)
                        await _owner._mediator.Publish(new NetworkBeforeShutdownNotification());
                    if (!ReferenceEquals(runner, _owner._runner))
                        throw new InvalidOperationException("Runner changed during shutdown.");
                    _owner._lifecycle.InvalidateGeneration();
                    var shutdown = runner.Shutdown();
                    if (releaseImmediately && ReferenceEquals(runner, _owner._runner))
                    {
                        _owner._lifecycle.ReleaseRunnerReferences();
                        _owner._activePlayers.Clear();
                    }

                    await shutdown.AsUniTask();
                    if (ReferenceEquals(runner, _owner._runner))
                    {
                        _owner._lifecycle.DestroyRunnerObject();
                        _owner._activePlayers.Clear();
                    }
                }
                catch (Exception error)
                {
                    if (!_owner._generationValid && ReferenceEquals(runner, _owner._runner))
                        _owner._shutdownFailed = true;
                    failure = error;
                }
                finally
                {
                    if (ReferenceEquals(completion, _owner._shutdownCompletion))
                        _owner._shutdownCompletion = null;
                }

                if (failure != null) completion.TrySetException(failure);
                else completion.TrySetResult();
            }
        }

        private sealed class FusionRunnerLifecycle
        {
            private readonly FusionRunnerController _owner;

            public FusionRunnerLifecycle(FusionRunnerController owner) => _owner = owner;

            public void RegisterCallbacks(INetworkRunnerCallbacks callbacks)
            {
                if (callbacks == null)
                {
                    throw new ArgumentNullException(nameof(callbacks));
                }

                if (_owner._pendingCallbacks.Contains(callbacks))
                {
                    return;
                }

                _owner._pendingCallbacks.Add(callbacks);

                if (_owner.IsRunning)
                {
                    _owner._runner.AddCallbacks(callbacks);
                }
            }

            public void LoadNetworkScene(string scenePath)
            {
                ValidateSceneLoad(scenePath);
                _owner._runner.LoadScene(scenePath);
            }

            public async UniTask LoadNetworkSceneAsync(string scenePath, CancellationToken cancellationToken = default)
            {
                ValidateSceneLoad(scenePath);
                cancellationToken.ThrowIfCancellationRequested();
                await _owner._runner.LoadScene(scenePath);
            }

            public void Dispose()
            {
                if (_owner._disposed)
                {
                    return;
                }

                _owner._disposed = true;
                DestroyRunnerObject();
                _owner._pendingCallbacks.Clear();
                _owner._activePlayers.Clear();
            }

            /// <summary>
            /// Источник ввода резолвится здесь, а не лежит зависимостью конструктора: он сам
            /// принимает <see cref="INetworkRunnerAccessor"/>, то есть этот же объект, и пара
            /// замкнулась бы. Резолв обязателен — контейнер создаёт синглтоны лениво, а подписка
            /// на <c>OnInput</c> происходит в конструкторе источника. Без обращения источник
            /// не рождается, Fusion шлёт пустой ввод, и игрок стоит на месте.
            /// </summary>
            public void CreateRunnerObject(NetworkMode mode)
            {
                _owner._runnerObject = new GameObject(RunnerObjectName);
                UnityEngine.Object.DontDestroyOnLoad(_owner._runnerObject);

                _owner._runner = _owner._runnerObject.AddComponent<NetworkRunner>();
                _owner.SessionGeneration++;
                _owner._generationValid = true;
                _owner._runner.ProvideInput = true;

                _owner._sceneManager = _owner._runnerObject.AddComponent<NetworkSceneManagerDefault>();

                _owner._objectProvider = _owner._runnerObject.AddComponent<ReflexNetworkObjectProvider>();
                _owner._objectProvider.SetContainer(_owner._container);

                _owner._container.Resolve<INetworkInputSource>();
                if (mode == NetworkMode.Shared)
                    _owner._runnerObject.AddComponent<SharedMessageRpc>()
                        .Bind((FusionMessenger)_owner._container.Resolve<INetworkMessenger>());

                var generation = _owner.SessionGeneration;
                _owner._runnerObject.AddComponent<NetworkTickRelay>().Bind(_owner._container.Resolve<NetworkTickSource>(),
                    () => _owner._generationValid && _owner.SessionGeneration == generation);

                _owner._runner.AddCallbacks(_owner);
                for (var i = 0; i < _owner._pendingCallbacks.Count; i++)
                {
                    _owner._runner.AddCallbacks(_owner._pendingCallbacks[i]);
                }
            }

            public void DestroyRunnerObject()
            {
                if (_owner._runnerObject != null)
                {
                    UnityEngine.Object.Destroy(_owner._runnerObject);
                }

                ReleaseRunnerReferences();
            }

            public void ReleaseRunnerReferences()
            {
                InvalidateGeneration();
                _owner._shutdownFailed = false;
                _owner._runnerObject = null;
                _owner._runner = null;
                _owner._sceneManager = null;
                _owner._objectProvider = null;
            }

            public void InvalidateGeneration()
            {
                if (!_owner._generationValid) return;
                _owner._generationValid = false;
                _owner._acceptConnection = null;
                _owner._playerConnected = null;
            }

            private void ValidateSceneLoad(string scenePath)
            {
                _owner.ThrowIfDisposed();

                if (!_owner.IsRunning)
                {
                    throw new InvalidOperationException("Сетевая сцена не может быть загружена: сессия не запущена");
                }

                if (!_owner.IsStateAuthority)
                {
                    throw new InvalidOperationException("Сетевую сцену грузит только state authority");
                }

                if (string.IsNullOrEmpty(scenePath))
                {
                    throw new ArgumentException("Путь сцены пуст", nameof(scenePath));
                }
            }

            public void RebuildActivePlayers()
            {
                _owner._activePlayers.Clear();

                if (!_owner.IsRunning)
                {
                    return;
                }

                foreach (var player in _owner._runner.ActivePlayers)
                {
                    _owner._activePlayers.Add(player.ToCore());
                }
            }
        }

        private sealed class FusionRunnerCallbacks
        {
            private readonly FusionRunnerController _owner;

            public FusionRunnerCallbacks(FusionRunnerController owner) => _owner = owner;

            public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token)
            {
                if (!ReferenceEquals(runner, _owner._runner) || !_owner._generationValid)
                {
                    request.Refuse();
                    return;
                }

                var acceptConnection = _owner._acceptConnection;
                if (acceptConnection == null) return;

                request.Refuse();
                try
                {
                    if (acceptConnection(token) && ReferenceEquals(runner, _owner._runner) && _owner._generationValid) request.Accept();
                }
                catch (Exception)
                {
                    _owner._logger.Warn("[Network] Проверка допуска подключения завершилась ошибкой.");
                }
            }

            public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner) || !_owner._generationValid) return;
                var id = player.ToCore();
                if (runner.IsServer && _owner._playerConnected is { } playerConnected)
                {
                    try
                    {
                        playerConnected(id, runner.GetPlayerConnectionToken(player));
                    }
                    catch (Exception)
                    {
                        if (runner != null && ReferenceEquals(runner, _owner._runner) && _owner._generationValid && player != runner.LocalPlayer)
                            runner.Disconnect(player);
                        _owner._logger.Warn("[Network] Обработка подключения игрока завершилась ошибкой.");
                        return;
                    }
                }

                if (!ReferenceEquals(runner, _owner._runner) || !_owner._generationValid) return;
                _owner._lifecycle.RebuildActivePlayers();
                _owner._mediator.Publish(new NetworkPlayerJoinedNotification(id, player == runner.LocalPlayer, _owner.SessionGeneration)).Forget();
            }

            public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner)) return;
                _owner._lifecycle.RebuildActivePlayers();
                _owner._mediator.Publish(new NetworkPlayerLeftNotification(player.ToCore())).Forget();
            }

            public void OnConnectedToServer(NetworkRunner runner)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner) || !_owner._generationValid) return;
                _owner._mediator.Publish(new NetworkConnectedNotification(runner.SessionInfo.ToCore())).Forget();
            }

            public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner)) return;
                _owner._logger.Warn("[Network] Отключение от сервера: {0}", reason);
                if (!ReferenceEquals(runner, _owner._runner)) return;
                _owner._mediator.Publish(new NetworkDisconnectedNotification(reason.ToCore())).Forget();
            }

            public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner)) return;
                _owner._logger.Error("[Network] Подключение не удалось: {0} ({1})", reason, remoteAddress);
                if (!ReferenceEquals(runner, _owner._runner)) return;
                _owner._mediator.Publish(new NetworkConnectFailedNotification(reason.ToCore(), remoteAddress.ToString())).Forget();
            }

            public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner)) return;
                _owner._lifecycle.InvalidateGeneration();
                _owner._activePlayers.Clear();
                _owner._logger.Info("[Network] Сессия остановлена: {0}", shutdownReason);
                if (!ReferenceEquals(runner, _owner._runner)) return;
                _owner._mediator.Publish(new NetworkShutdownNotification(shutdownReason.ToCore())).Forget();
            }

            public void OnSceneLoadDone(NetworkRunner runner)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner) || !_owner._generationValid) return;
                _owner._objectProvider.InjectSceneObjects();
                if (!ReferenceEquals(runner, _owner._runner) || !_owner._generationValid) return;
                _owner._mediator.Publish(new NetworkSceneLoadDoneNotification()).Forget();
            }

            public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken)
            {
                if (runner == null || !ReferenceEquals(runner, _owner._runner)) return;
                _owner._logger.Warn("[Network] Миграция хоста");
                if (!ReferenceEquals(runner, _owner._runner)) return;
                _owner._mediator.Publish(new NetworkHostMigrationNotification()).Forget();
            }
        }
    }
}
