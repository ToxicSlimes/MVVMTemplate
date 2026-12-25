using System;
using FFS.Libraries.StaticEcs;

namespace Core.Infrastructure.StaticEcs
{
    /// <summary>
    /// Base for feature repositories that expose named access to StaticEcs data of one world.
    /// Systems and services should depend on concrete repositories instead of the static world.
    /// </summary>
    /// <remarks>Construct after the world is created, for example from <see cref="INetworkStaticEcsFeature.Configure"/>.</remarks>
    public abstract class StaticEcsRepository<TWorld> where TWorld : struct, IWorldType
    {
        private readonly bool _allowDeferredWorld;

        protected StaticEcsRepository() : this(allowDeferredWorld: false) { }

        protected StaticEcsRepository(bool allowDeferredWorld)
        {
            if (!allowDeferredWorld && World<TWorld>.Status == WorldStatus.NotCreated)
                throw new InvalidOperationException("The StaticEcs world is not created.");
            _allowDeferredWorld = allowDeferredWorld;
        }

        protected World<TWorld>.Entity CreateEntity() => CreateEntity<Default>();

        protected World<TWorld>.Entity CreateEntity<TEntityType>() where TEntityType : struct, IEntityType
        {
            if (_allowDeferredWorld && !World<TWorld>.IsWorldInitialized)
                throw new InvalidOperationException("The StaticEcs world is not initialized.");

            return World<TWorld>.NewEntity<TEntityType>();
        }

        protected bool RemoveEntity(World<TWorld>.Entity entity) => entity.Destroy();

        protected ref TComponent AddComponent<TComponent>(World<TWorld>.Entity entity)
            where TComponent : struct, IComponent => ref entity.Add<TComponent>();

        protected ref TComponent GetComponent<TComponent>(World<TWorld>.Entity entity)
            where TComponent : struct, IComponent => ref entity.Ref<TComponent>();

        protected bool HasComponent<TComponent>(World<TWorld>.Entity entity)
            where TComponent : struct, IComponent => entity.Has<TComponent>();
    }
}
