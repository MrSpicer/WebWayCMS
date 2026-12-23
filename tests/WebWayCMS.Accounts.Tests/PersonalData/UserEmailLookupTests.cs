using Microsoft.Extensions.DependencyInjection;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class UserEmailLookupTests
{
    [Test]
    public void Constructor_NullContext_Throws()
    {
        Assert.That(() => new UserEmailLookup(null!), Throws.ArgumentNullException);
    }

    [Test]
    public async Task FindEmailAsync_ReturnsTheEmail_OrNull()
    {
        using var provider = PersonalDataTestHost.Create();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Microsoft.AspNetCore.Identity.IdentityUser>>();
        var user = await PersonalDataTestHost.CreateUserAsync(users, "person@example.com");
        var lookup = new UserEmailLookup(context);

        var email = await lookup.FindEmailAsync(user.Id);
        var missing = await lookup.FindEmailAsync("missing");
        Assert.Multiple(() =>
        {
            Assert.That(email, Is.EqualTo("person@example.com"));
            Assert.That(missing, Is.Null);
        });
    }
}
