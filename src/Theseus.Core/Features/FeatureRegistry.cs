namespace Theseus.Core.Features;

/// <summary>
/// The single thing a feature module talks to: shared services by type, and ordered lists of
/// contributions by type. Filled once at startup on one thread, then only read.
/// </summary>
public sealed class FeatureRegistry
{
    private readonly Dictionary<Type, object> _services = [];
    private readonly Dictionary<Type, List<object>> _contributions = [];

    /// <exception cref="InvalidOperationException">A service of this type is already registered.</exception>
    public void AddService<T>(T service)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(service);

        if (!_services.TryAdd(typeof(T), service))
        {
            throw new InvalidOperationException(
                $"A service of type {typeof(T).FullName} is already registered. Each service type is registered once.");
        }
    }

    /// <exception cref="InvalidOperationException">No service of this type is registered.</exception>
    public T Service<T>()
        where T : notnull
    {
        if (_services.TryGetValue(typeof(T), out object? service))
        {
            return (T)service;
        }

        throw new InvalidOperationException(
            $"No service of type {typeof(T).FullName} is registered. Register it in the composition root, or in a module listed before the one asking for it.");
    }

    public void Add<T>(T contribution)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(contribution);

        if (!_contributions.TryGetValue(typeof(T), out List<object>? list))
        {
            list = [];
            _contributions[typeof(T)] = list;
        }

        list.Add(contribution);
    }

    /// <summary>Every contribution of this type, in the order it was added.</summary>
    public IReadOnlyList<T> Contributions<T>()
        where T : notnull =>
        _contributions.TryGetValue(typeof(T), out List<object>? list) ? [.. list.Cast<T>()] : [];

    /// <summary>Runs every module in order.</summary>
    /// <exception cref="InvalidOperationException">Two modules share a name.</exception>
    public void Run(IReadOnlyList<IFeatureModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);

        foreach (IFeatureModule module in modules)
        {
            if (!names.Add(module.Name))
            {
                throw new InvalidOperationException(
                    $"Two feature modules are named '{module.Name}'. Module names must be unique.");
            }

            module.Register(this);
        }
    }
}
