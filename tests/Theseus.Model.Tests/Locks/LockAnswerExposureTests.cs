using System.Reflection;
using Theseus.Model.Locks;

namespace Theseus.Tests.Locks;

/// <summary>
/// A lock answer goes to whoever asked, so the only token it may carry is the asker's own. Everything it
/// says about anyone else is a public view with no token.
/// </summary>
[TestFixture]
public class LockAnswerExposureTests
{
    [Test]
    public void NoTypeALockAnswerReaches_HasATokenProperty_ApartFromTheAskersOwn()
    {
        List<string> found = [];

        Walk(typeof(LockAnswer), "LockAnswer", [], found);

        Assert.That(found, Is.EqualTo(new[] { "LockAnswer.Token" }));
    }

    [Test]
    public void AWaitingAnswer_NamesTheHolder_WithoutItsToken()
    {
        LockHolder holder = new LockTicket("secret-token", "tests", "Legacy job migration", "PersistenceTests.Jobs", HoldMode.Process,
            "key", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, GrantedUtc: DateTimeOffset.UnixEpoch).PublicView();

        Assert.That(holder.Who, Is.EqualTo("Legacy job migration"));
        Assert.That(holder.ToString(), Does.Not.Contain("secret-token"));
    }

    private static void Walk(Type type, string path, HashSet<Type> seen, List<string> found)
    {
        if (!seen.Add(type) || type.Assembly != typeof(LockAnswer).Assembly)
        {
            return;
        }

        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            string at = $"{path}.{property.Name}";

            if (property.Name.Contains("Token", StringComparison.OrdinalIgnoreCase))
            {
                found.Add(at);
            }

            Type inner = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

            if (inner.IsGenericType)
            {
                foreach (Type argument in inner.GetGenericArguments())
                {
                    Walk(argument, at, seen, found);
                }
            }
            else
            {
                Walk(inner, at, seen, found);
            }
        }
    }
}
