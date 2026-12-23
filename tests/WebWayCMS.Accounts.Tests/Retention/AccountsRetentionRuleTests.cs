using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Accounts.Retention;
using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Users;
using WebWayCMS.Users;

namespace WebWayCMS.Accounts.Tests.PersonalData;

[TestFixture]
public class AccountsRetentionRuleTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);

    private ServiceProvider _provider = null!;
    private IServiceScope _scope = null!;
    private AccountsDbContext _context = null!;
    private IPersonalDataService _personal = null!;
    private IUserAdminService _admin = null!;

    [SetUp]
    public void SetUp()
    {
        _provider = PersonalDataTestHost.Create();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        _personal = Substitute.For<IPersonalDataService>();
        _admin = Substitute.For<IUserAdminService>();
    }

    [TearDown]
    public void TearDown()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private ServiceProvider Services(int invitationDays = 7)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_context);
        services.AddSingleton(_personal);
        services.AddSingleton(_admin);
        services.AddSingleton(Options.Create(new UserManagementOptions { InvitationLifetimeDays = invitationDays }));
        return services.BuildServiceProvider();
    }

    private async Task<string> UserAsync(string? invitedUtc = null, bool isDeleted = false, string? passwordHash = null,
        bool emailConfirmed = false, DateTime? deletedUtc = null)
    {
        var id = Guid.NewGuid().ToString();
        _context.Set<IdentityUser>().Add(new IdentityUser
        {
            Id = id, UserName = id, Email = $"{id}@example.com", NormalizedUserName = id.ToUpperInvariant(),
            PasswordHash = passwordHash, EmailConfirmed = emailConfirmed,
        });
        if (invitedUtc != null || isDeleted || deletedUtc != null)
        {
            _context.Set<UserProfileDTO>().Add(new UserProfileDTO
            {
                UserId = id,
                InvitedUtc = invitedUtc == null ? null : DateTime.Parse(invitedUtc),
                IsDeleted = isDeleted,
                DeletedUtc = deletedUtc,
            });
        }
        await _context.SaveChangesAsync();
        return id;
    }

    [Test]
    public void DeletedUsersRule_Properties()
    {
        var rule = new DeletedUsersRetentionRule();
        Assert.Multiple(() =>
        {
            Assert.That(rule.Key, Is.EqualTo("DeletedUsers"));
            Assert.That(rule.DefaultDays, Is.EqualTo(30));
            Assert.That(rule.PerSite, Is.False);
        });
    }

    [Test]
    public void DeletedUsersRule_NullServices_Throws()
    {
        Assert.That(async () => await new DeletedUsersRetentionRule().RunAsync(null!, Now), Throws.ArgumentNullException);
    }

    [Test]
    public async Task DeletedUsersRule_ErasesOnlyExpiredDeletedUsersThatPassTheGuard()
    {
        var oldA = await UserAsync(isDeleted: true, deletedUtc: Now.AddDays(-31));
        var oldB = await UserAsync(isDeleted: true, deletedUtc: Now.AddDays(-31));
        var oldC = await UserAsync(isDeleted: true, deletedUtc: Now.AddDays(-31));
        var recent = await UserAsync(isDeleted: true, deletedUtc: Now.AddDays(-1));
        var live = await UserAsync();
        _admin.CanSelfDeleteAsync(oldA, Arg.Any<CancellationToken>()).Returns(UserAdminResult.Ok(oldA));
        _admin.CanSelfDeleteAsync(oldB, Arg.Any<CancellationToken>()).Returns(UserAdminResult.Fail("last admin"));
        _admin.CanSelfDeleteAsync(oldC, Arg.Any<CancellationToken>()).Returns(UserAdminResult.Ok(oldC));
        _personal.EraseAsync(oldA, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Ok());
        _personal.EraseAsync(oldC, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Failed("pending"));
        using var services = Services();

        var removed = await new DeletedUsersRetentionRule().RunAsync(services, Now.AddDays(-30));

        Assert.That(removed, Is.EqualTo(1));
        await _personal.Received(1).EraseAsync(oldA, Arg.Any<CancellationToken>());
        await _personal.DidNotReceive().EraseAsync(oldB, Arg.Any<CancellationToken>());
        await _personal.Received(1).EraseAsync(oldC, Arg.Any<CancellationToken>());
        await _personal.DidNotReceive().EraseAsync(recent, Arg.Any<CancellationToken>());
        await _personal.DidNotReceive().EraseAsync(live, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeletedUsersRule_NoExpiredUsers_ReturnsZero()
    {
        await UserAsync(isDeleted: true, deletedUtc: Now.AddDays(-1));
        using var services = Services();

        Assert.That(await new DeletedUsersRetentionRule().RunAsync(services, Now.AddDays(-30)), Is.Zero);
    }

    [Test]
    public void ExpiredInvitationsRule_Properties()
    {
        var rule = new ExpiredInvitationsRetentionRule();
        Assert.Multiple(() =>
        {
            Assert.That(rule.Key, Is.EqualTo("ExpiredInvitations"));
            Assert.That(rule.DefaultDays, Is.EqualTo(30));
            Assert.That(rule.PerSite, Is.False);
        });
    }

    [Test]
    public void ExpiredInvitationsRule_NullServices_Throws()
    {
        Assert.That(async () => await new ExpiredInvitationsRetentionRule().RunAsync(null!, Now), Throws.ArgumentNullException);
    }

    [Test]
    public async Task ExpiredInvitationsRule_ErasesOnlyExpiredPendingInvitations()
    {
        var oldPending = await UserAsync(invitedUtc: Now.AddDays(-40).ToString("o"));
        var oldFail = await UserAsync(invitedUtc: Now.AddDays(-40).ToString("o"));
        var accepted = await UserAsync(invitedUtc: Now.AddDays(-40).ToString("o"), passwordHash: "hash");
        var confirmed = await UserAsync(invitedUtc: Now.AddDays(-40).ToString("o"), emailConfirmed: true);
        var recent = await UserAsync(invitedUtc: Now.AddDays(-1).ToString("o"));
        var deleted = await UserAsync(invitedUtc: Now.AddDays(-40).ToString("o"), isDeleted: true, deletedUtc: Now.AddDays(-5));
        var noProfile = await UserAsync();
        _personal.EraseAsync(oldPending, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Ok());
        _personal.EraseAsync(oldFail, Arg.Any<CancellationToken>()).Returns(PersonalDataEraseResult.Failed("pending"));
        using var services = Services();

        var removed = await new ExpiredInvitationsRetentionRule().RunAsync(services, Now.AddDays(-30));

        Assert.That(removed, Is.EqualTo(1));
        await _personal.Received(1).EraseAsync(oldPending, Arg.Any<CancellationToken>());
        await _personal.Received(1).EraseAsync(oldFail, Arg.Any<CancellationToken>());
        foreach (var id in new[] { accepted, confirmed, recent, deleted, noProfile })
            await _personal.DidNotReceive().EraseAsync(id, Arg.Any<CancellationToken>());
    }
}
