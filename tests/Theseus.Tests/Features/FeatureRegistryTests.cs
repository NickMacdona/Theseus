using Theseus.Core.Features;

namespace Theseus.Tests.Features;

[TestFixture]
public class FeatureRegistryTests
{
    [Test]
    public void Service_ReturnsTheInstanceRegisteredForItsType()
    {
        FeatureRegistry registry = new();
        Uri service = new("https://example.test/");

        registry.AddService(service);

        Assert.That(registry.Service<Uri>(), Is.SameAs(service));
    }

    [Test]
    public void Service_ThrowsNamingTheMissingType()
    {
        FeatureRegistry registry = new();

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(() => registry.Service<Uri>())!;

        Assert.That(thrown.Message, Does.Contain("System.Uri"));
    }

    [Test]
    public void AddService_ThrowsWhenTheTypeIsAlreadyRegistered()
    {
        FeatureRegistry registry = new();
        registry.AddService(new Uri("https://example.test/one"));

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => registry.AddService(new Uri("https://example.test/two")))!;

        Assert.That(thrown.Message, Does.Contain("System.Uri"));
    }

    [Test]
    public void AddService_KeepsAnInterfaceAndItsImplementationApart()
    {
        FeatureRegistry registry = new();
        List<string> list = ["one"];

        registry.AddService<IReadOnlyList<string>>(list);

        Assert.That(registry.Service<IReadOnlyList<string>>(), Is.SameAs(list));
        Assert.Throws<InvalidOperationException>(() => registry.Service<List<string>>());
    }

    [Test]
    public void Contributions_ReturnsThemInTheOrderAdded()
    {
        FeatureRegistry registry = new();

        registry.Add("first");
        registry.Add("second");
        registry.Add(3);

        Assert.That(registry.Contributions<string>(), Is.EqualTo(new[] { "first", "second" }));
        Assert.That(registry.Contributions<int>(), Is.EqualTo(new[] { 3 }));
    }

    [Test]
    public void Contributions_IsEmptyForATypeNobodyContributed()
    {
        Assert.That(new FeatureRegistry().Contributions<string>(), Is.Empty);
    }

    [Test]
    public void Run_RegistersEveryModuleInOrder()
    {
        FeatureRegistry registry = new();

        registry.Run([new NamingModule("one"), new NamingModule("two")]);

        Assert.That(registry.Contributions<string>(), Is.EqualTo(new[] { "one", "two" }));
    }

    [Test]
    public void Run_ThrowsWhenTwoModulesShareAName()
    {
        FeatureRegistry registry = new();

        InvalidOperationException thrown = Assert.Throws<InvalidOperationException>(
            () => registry.Run([new NamingModule("same"), new NamingModule("Same")]))!;

        Assert.That(thrown.Message, Does.Contain("Same"));
    }

    private sealed class NamingModule(string name) : IFeatureModule
    {
        public string Name => name;

        public void Register(FeatureRegistry registry) => registry.Add(name);
    }
}
