namespace Core.Mediator.Registration
{
    using System;
    using System.Collections.Generic;
    using Core.Mediator.Abstractions;
    using Core.Mediator.Handlers;
    using Core.Mediator.Implementation;
    using Core.Mediator.Publishing;
    using Reflex.Core;

    internal sealed class MediatorReflexRegistration
    {
        private readonly ContainerBuilder _containerBuilder;
        private readonly ServiceLifetime _defaultLifetime;

        internal MediatorReflexRegistration(ContainerBuilder containerBuilder, ServiceLifetime defaultLifetime)
        {
            _containerBuilder = containerBuilder;
            _defaultLifetime = defaultLifetime;
        }

        internal void RegisterMediator(Type notificationPublisherType)
        {
            _containerBuilder.AddSingleton(notificationPublisherType, typeof(INotificationPublisher));
            _containerBuilder.AddSingleton<IMediator>(c =>
                new Mediator(c, c.Resolve<INotificationPublisher>()));

            _containerBuilder.AddSingleton<ISender>(c => c.Resolve<IMediator>());
            _containerBuilder.AddSingleton<IPublisher>(c => c.Resolve<IMediator>());
        }

        internal void RegisterHandlers(IReadOnlyList<HandlerDescriptor> handlers)
        {
            foreach (var descriptor in handlers)
            {
                var lifetime = descriptor.Lifetime ?? _defaultLifetime;
                var interfaceType = BuildHandlerInterfaceType(descriptor);
                RegisterHandlerWithInterface(descriptor.HandlerType, interfaceType, lifetime);
            }
        }

        private static Type BuildHandlerInterfaceType(HandlerDescriptor descriptor)
        {
            if (descriptor.ResponseType == null)
            {
                return typeof(INotificationHandler<>).MakeGenericType(descriptor.RequestType);
            }

            if (descriptor.HandlerType.GetInterfaces().Length > 0 &&
                Array.Exists(descriptor.HandlerType.GetInterfaces(),
                    i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IStreamRequestHandler<,>)))
            {
                return typeof(IStreamRequestHandler<,>).MakeGenericType(
                    descriptor.RequestType,
                    descriptor.ResponseType);
            }

            return typeof(IRequestHandler<,>).MakeGenericType(
                descriptor.RequestType,
                descriptor.ResponseType);
        }

        private void RegisterHandlerWithInterface(Type handlerType, Type interfaceType, ServiceLifetime lifetime)
        {
            switch (lifetime)
            {
                case ServiceLifetime.Singleton:
                    _containerBuilder.AddSingleton(handlerType, interfaceType);
                    break;
                case ServiceLifetime.Scoped:
                case ServiceLifetime.Transient:
                default:
                    _containerBuilder.AddTransient(handlerType, interfaceType);
                    break;
            }
        }

        internal void RegisterTypes(IReadOnlyList<Type> types, ServiceLifetime lifetime)
        {
            foreach (var type in types)
            {
                RegisterByLifetime(type, lifetime);
            }
        }

        private void RegisterByLifetime(Type type, ServiceLifetime lifetime)
        {
            switch (lifetime)
            {
                case ServiceLifetime.Singleton:
                    _containerBuilder.AddSingleton(type);
                    break;
                case ServiceLifetime.Scoped:
                case ServiceLifetime.Transient:
                default:
                    _containerBuilder.AddTransient(type);
                    break;
            }
        }
    }
}
