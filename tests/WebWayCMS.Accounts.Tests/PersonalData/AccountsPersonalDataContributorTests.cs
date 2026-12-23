using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using NSubstitute;
using NSubstitute.Extensions;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class AccountsPersonalDataContributorTests
{
    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private UserManager<IdentityUser> _users = null!;
    private RoleManager<IdentityRole> _roles = null!;
    private AccountsPersonalDataContributor _contributor = null!;

    [SetUp]
    public async Task SetUp()
    {
        _provider = PersonalDataTestHost.Create();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        _roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await PersonalDataTestHost.CreateRolesAsync(_roles);
        _contributor = new AccountsPersonalDataContributor(_context, _users);
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Test]
    public void Constructor_NullArguments_Throw()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => new AccountsPersonalDataContributor(null!, _users), Throws.ArgumentNullException);
            Assert.That(() => new AccountsPersonalDataContributor(_context, null!), Throws.ArgumentNullException);
        });
    }

    [Test]
    public void Properties_AreAccountsAndCatalog()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_contributor.SectionName, Is.EqualTo("Accounts"));
            Assert.That(_contributor.Store, Is.EqualTo(WebWayCMS.PersonalData.PersonalDataStore.Catalog));
        });
    }

    [Test]
    public async Task Export_UnknownUser_IsNull()
    {
        Assert.That(await _contributor.ExportAsync("missing"), Is.Null);
    }

    private UserManager<IdentityUser> PasskeyUsers(params UserPasskeyInfo[] passkeys)
    {
        var sp = _scope.ServiceProvider;
        var users = Substitute.ForPartsOf<UserManager<IdentityUser>>(
            sp.GetRequiredService<IUserStore<IdentityUser>>(),
            sp.GetRequiredService<IOptions<IdentityOptions>>(),
            sp.GetRequiredService<IPasswordHasher<IdentityUser>>(),
            sp.GetServices<IUserValidator<IdentityUser>>(),
            sp.GetServices<IPasswordValidator<IdentityUser>>(),
            sp.GetRequiredService<ILookupNormalizer>(),
            sp.GetRequiredService<IdentityErrorDescriber>(),
            sp,
            sp.GetRequiredService<ILogger<UserManager<IdentityUser>>>());
        users.Configure().GetPasskeysAsync(Arg.Any<IdentityUser>()).Returns(passkeys.ToList());
        return users;
    }

    [Test]
    public async Task Export_IncludesOwnData_NeverSecrets()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "user@example.com", "Test-Pass-123!", "Editor");
        _context.Set<UserProfileDTO>().Add(new UserProfileDTO
        {
            UserId = user.Id, DisplayName = "User One", FirstName = "One", LastName = "User",
            LastLoginUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
            InvitedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            DeletedUtc = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc),
            InvitedBy = "other", DeletedBy = "other",
        });
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO
        {
            Id = Guid.NewGuid(), UserId = user.Id, RoleName = "Editor", Scope = SiteGrantScope.Site, ScopeId = Guid.NewGuid(),
        });
        await _context.SaveChangesAsync();
        await _users.AddLoginAsync(user, new UserLoginInfo("Google", "provider-key", "Google"));
        await _users.SetPhoneNumberAsync(user, "+15551234");
        await _users.UpdateAsync(user);
        _context.ChangeTracker.Clear();
        var passkey = new UserPasskeyInfo(
            [1, 2, 3], [4, 5], DateTimeOffset.UtcNow, 0, ["usb"], false, false, false, [6], [7]) { Name = "Laptop" };
        var contributor = new AccountsPersonalDataContributor(_context, PasskeyUsers(passkey));

        var raw = JsonSerializer.Serialize(await contributor.ExportAsync(user.Id));
        var json = JsonSerializer.Deserialize<JsonElement>(raw);

        Assert.Multiple(() =>
        {
            Assert.That(json.GetProperty("Identity").GetProperty("Email").GetString(), Is.EqualTo("user@example.com"));
            Assert.That(json.GetProperty("Identity").GetProperty("PhoneNumber").GetString(), Is.EqualTo("+15551234"));
            Assert.That(json.GetProperty("Roles").EnumerateArray().Select(e => e.GetString()), Is.EquivalentTo(new[] { "Editor" }));
            Assert.That(json.GetProperty("Grants").GetArrayLength(), Is.EqualTo(1));
            Assert.That(json.GetProperty("ExternalLogins").GetArrayLength(), Is.EqualTo(1));
            Assert.That(json.GetProperty("Passkeys")[0].GetProperty("Name").GetString(), Is.EqualTo("Laptop"));
            Assert.That(json.GetProperty("Profile").GetProperty("DisplayName").GetString(), Is.EqualTo("User One"));
            Assert.That(raw, Does.Not.Contain("PasswordHash"));
            Assert.That(raw, Does.Not.Contain("SecurityStamp"));
            Assert.That(raw, Does.Not.Contain("AuthenticatorKey"));
            Assert.That(raw, Does.Not.Contain("PublicKey").And.Not.Contain("CredentialId"));
            Assert.That(raw, Does.Not.Contain("other"));
        });
    }

    [Test]
    public async Task Export_WithoutProfile_ProfileIsNull()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "user@example.com");
        var raw = JsonSerializer.Serialize(await _contributor.ExportAsync(user.Id));
        var json = JsonSerializer.Deserialize<JsonElement>(raw);

        Assert.That(json.GetProperty("Profile").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public async Task Erase_RemovesProfileGrantsLoginsTokensPasskeysAndRoles()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, "user@example.com", "Test-Pass-123!", "Editor");
        _context.Set<UserProfileDTO>().Add(new UserProfileDTO { UserId = user.Id, DisplayName = "User One" });
        _context.Set<SiteGrantDTO>().Add(new SiteGrantDTO
        {
            Id = Guid.NewGuid(), UserId = user.Id, RoleName = "Editor", Scope = SiteGrantScope.Site, ScopeId = Guid.NewGuid(),
        });
        _context.Set<IdentityUserToken<string>>().Add(new IdentityUserToken<string>
        {
            UserId = user.Id, LoginProvider = "p", Name = "n", Value = "v",
        });
        await _context.SaveChangesAsync();
        await _users.AddLoginAsync(user, new UserLoginInfo("Google", "key", "Google"));
        await _users.AddOrUpdatePasskeyAsync(user, new UserPasskeyInfo(
            [1, 2], [3], DateTimeOffset.UtcNow, 0, [], false, false, false, [4], [5]) { Name = "Laptop" });
        _context.ChangeTracker.Clear();

        await _contributor.EraseAsync(user.Id);

        var profile = await _context.Set<UserProfileDTO>().AnyAsync(p => p.UserId == user.Id);
        var grant = await _context.Set<SiteGrantDTO>().AnyAsync(g => g.UserId == user.Id);
        var role = await _context.Set<IdentityUserRole<string>>().AnyAsync(r => r.UserId == user.Id);
        var login = await _context.Set<IdentityUserLogin<string>>().AnyAsync(l => l.UserId == user.Id);
        var token = await _context.Set<IdentityUserToken<string>>().AnyAsync(t => t.UserId == user.Id);
        var passkey = await _context.Set<IdentityUserPasskey<string>>().AnyAsync(p => p.UserId == user.Id);
        var userExists = await _context.Set<IdentityUser>().AnyAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.False);
            Assert.That(grant, Is.False);
            Assert.That(role, Is.False);
            Assert.That(login, Is.False);
            Assert.That(token, Is.False);
            Assert.That(passkey, Is.False);
            Assert.That(userExists, Is.True);
        });
    }

    [Test]
    public async Task Erase_BlankId_DoesNothing()
    {
        await _contributor.EraseAsync(" ");
        Assert.That(_context.ChangeTracker.HasChanges(), Is.False);
    }
}
