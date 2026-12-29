namespace Core.Mediator.Registration
{
    using System;
    using System.Collections.Generic;
    using Core.Mediator.Abstractions;
    using Core.Mediator.Handlers;
    using Core.Mediator.Pipeline;
    using Core.Mediator.Publishing;
    using Reflex.Core;

    public sealed class MediatorBuilder
    {
        private readonly ContainerBuilder _containerBuilder;
        private readonly List<HandlerDescriptor> _requestHandlers = new();
        private readonly List<HandlerDescriptor> _notificationHandlers = new();
        private readonly List<HandlerDescriptor> _streamHandlers = new();
        private readonly List<Type> _behaviorTypes = new();
        private readonly List<Type> _preProcessorTypes = new();
        private readonly List<Type> _postProcessorTypes = new();

        private Type _notificationPublisherType = typeof(SequentialPublisher);
        private ServiceLifetime _defaultLifetime = ServiceLifetime.Transient;

        internal MediatorBuilder(ContainerBuilder containerBuilder)
        {
            _containerBuilder = containerBuilder ?? throw new ArgumentNullException(nameof(containerBuilder));
        }

        public MediatorBuilder AddHandler<TRequest, TResponse, THandler>(
            ServiceLifetime lifetime = ServiceLifetime.Transient)
            where TRequest : IRequest<TResponse>
            where THandler : class, IRequestHandler<TRequest, TResponse>
        {
            _requestHandlers.Add(new HandlerDescriptor(
                typeof(TRequest),
                typeof(TResponse),
                typeof(THandler),
                lifetime));

            return this;
        }

        public MediatorBuilder AddHandler<TRequest, THandler>(
            ServiceLifetime lifetime = ServiceLifetime.Transient)
            where TRequest : IRequest
            where THandler : class, IRequestHandler<TRequest>
        {
            _requestHandlers.Add(new HandlerDescriptor(
                typeof(TRequest),
                typeof(Nothing),
                typeof(THandler),
                lifetime));

            return this;
        }

        public MediatorBuilder AddNotificationHandler<TNotification, THandler>(
            ServiceLifetime lifetime = ServiceLifetime.Transient)
            where TNotification : INotification
            where THandler : class, INotificationHandler<TNotification>
        {
            _notificationHandlers.Add(new HandlerDescriptor(
                typeof(TNotification),
                null,
                typeof(THandler),
                lifetime));

            return this;
        }

        public MediatorBuilder AddStreamHandler<TRequest, TResponse, THandler>(
            ServiceLifetime lifetime = ServiceLifetime.Transient)
            where TRequest : IStreamRequest<TResponse>
            where THandler : class, IStreamRequestHandler<TRequest, TResponse>
        {
            _streamHandlers.Add(new HandlerDescriptor(
                typeof(TRequest),
                typeof(TResponse),
                typeof(THandler),
                lifetime));

            return this;
        }

        public MediatorBuilder AddBehavior<TBehavior>()
            where TBehavior : class
        {
            _behaviorTypes.Add(typeof(TBehavior));
            return this;
        }

        public MediatorBuilder AddPreProcessor<TRequest, TProcessor>()
            where TRequest : notnull
            where TProcessor : class, IRequestPreProcessor<TRequest>
        {
            _preProcessorTypes.Add(typeof(TProcessor));
            return this;
        }

        public MediatorBuilder AddPostProcessor<TRequest, TResponse, TProcessor>()
            where TRequest : notnull
            where TProcessor : class, IRequestPostProcessor<TRequest, TResponse>
        {
            _postProcessorTypes.Add(typeof(TProcessor));
            return this;
        }

        public MediatorBuilder UseNotificationPublisher<TPublisher>()
            where TPublisher : class, INotificationPublisher
        {
            _notificationPublisherType = typeof(TPublisher);
            return this;
        }

        public MediatorBuilder SetDefaultLifetime(ServiceLifetime lifetime)
        {
            _defaultLifetime = lifetime;
            return this;
        }

        internal void Build()
        {
            var registry = new HandlerRegistry(
                _requestHandlers,
                _notificationHandlers,
                _streamHandlers,
                _behaviorTypes,
                _preProcessorTypes,
                _postProcessorTypes);

            _containerBuilder.AddSingleton<IHandlerRegistry>(_ => registry);
            var registration = new MediatorReflexRegistration(_containerBuilder, _defaultLifetime);
            registration.RegisterMediator(_notificationPublisherType);
            registration.RegisterHandlers(_requestHandlers);
            registration.RegisterHandlers(_notificationHandlers);
            registration.RegisterHandlers(_streamHandlers);
            registration.RegisterTypes(_behaviorTypes, ServiceLifetime.Transient);
            registration.RegisterTypes(_preProcessorTypes, ServiceLifetime.Transient);
            registration.RegisterTypes(_postProcessorTypes, ServiceLifetime.Transient);
        }
    }
}
