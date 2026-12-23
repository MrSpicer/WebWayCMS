using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class UserAdminPersonalDataTests
{
    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private UserManager<IdentityUser> _users = null!;
    private RoleManager<IdentityRole> _roles = null!;
    private IPersonalDataService _personalData = null!;
    private UserAdminService _service = null!;
    private string _actor = null!;

    [SetUp]
    public async Task SetUp()
    {
        _provider = PersonalDataTestHost.Create();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _users = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        _roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await PersonalDataTestHost.CreateRolesAsync(_roles);
        _actor = (await PersonalDataTestHost.CreateUserAsync(_users, UniqueEmail())).Id;
        _personalData = Substitute.For<IPersonalDataService>();
        _service = new UserAdminService(_context, _users, _roles, [], changes: null, personalData: _personalData);
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    private async Task<string> DeletedUserAsync()
    {
        var user = await PersonalDataTestHost.CreateUserAsync(_users, UniqueEmail());
        _context.Set<UserProfileDTO>().Add(new UserProfileDTO { UserId = user.Id, IsDeleted = true, DeletedUtc = DateTime.UtcNow });
        await _context.SaveChangesAsync();
        return user.Id;
    }

    [Test]
    public async Task Purge_WithoutPurgePermission_IsRefused()
    {
        var target = await DeletedUserAsync();
        _personalData.CanPurgeAsync(_actor, target, Arg.Any<CancellationToken>()).Returns(false);

        var result = await _service.PurgeAsync(target, _actor);

        Assert.That(result.Success, Is.False);
        Assert.That(result.ErrorMessage, Is.EqualTo(UserAdminService.PurgeOutsideSiteMessage));
        await _personalData.DidNotReceiveWithAnyArgs().EraseAsync(default!, default);
    }

    [Test]
    public async Task Purge_UsesThePersonalDataService()
    {
        var target = await DeletedUserAsync();
        _personalData.CanPurgeAsync(_actor, target, Arg.Any<CancellationToken>()).Returns(true);
        _personalData.EraseAsync(target, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Ok());

        var result = await _service.PurgeAsync(target, _actor);

        Assert.That(result.Success, Is.True);
        await _personalData.Received(1).EraseAsync(target, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Purge_ErasureFailure_ReportsTheReasonOrDefault()
    {
        var target = await DeletedUserAsync();
        _personalData.CanPurgeAsync(_actor, target, Arg.Any<CancellationToken>()).Returns(true);
        _personalData.EraseAsync(target, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Failed("pending"));
        var first = await _service.PurgeAsync(target, _actor);
        _personalData.EraseAsync(target, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Failed(null!));
        var second = await _service.PurgeAsync(target, _actor);

        Assert.Multiple(() =>
        {
            Assert.That(first.Success, Is.False);
            Assert.That(first.ErrorMessage, Is.EqualTo("pending"));
            Assert.That(second.ErrorMessage, Is.EqualTo("The user could not be erased."));
        });
    }
}
