using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using Theseus.App.ViewModels;
using Theseus.ViewModels.Primitives;

namespace Theseus.Tests.ViewModels;

/// <summary>
/// A command property hands out the same command every time it is read. One made afresh on each read loses what the
/// window bound to, and each copy listens to its view model for as long as the view model lives.
/// </summary>
public sealed class CommandsMadeOnceTests
{
    [Test]
    public void EveryCommandProperty_ReturnsTheSameCommand_WhenReadTwice()
    {
        List<string> fresh = [];

        foreach (Type type in ViewModelTypes())
        {
            object instance = RuntimeHelpers.GetUninitializedObject(type);

            foreach (PropertyInfo property in CommandProperties(type))
            {
                if (Read(property, instance) is { } first && Read(property, instance) is { } second && !ReferenceEquals(first, second))
                {
                    fresh.Add($"{type.Name}.{property.Name}");
                }
            }
        }

        Assert.That(fresh, Is.Empty, "Make the command once, in the constructor, and return it");
    }

    private static IEnumerable<Type> ViewModelTypes() =>
        new[] { typeof(ObservableObject).Assembly, typeof(Command).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }
                           && !typeof(DependencyObject).IsAssignableFrom(type)
                           && !typeof(Delegate).IsAssignableFrom(type)
                           && CommandProperties(type).Any());

    private static IEnumerable<PropertyInfo> CommandProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead
                               && property.GetIndexParameters().Length == 0
                               && typeof(ICommand).IsAssignableFrom(property.PropertyType));

    // A getter that needs what a constructor would have set throws on an uninitialised object; such a getter reads a
    // field, so it is not the kind that makes a command on each read.
    private static object? Read(PropertyInfo property, object instance)
    {
        try
        {
            return property.GetValue(instance);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
