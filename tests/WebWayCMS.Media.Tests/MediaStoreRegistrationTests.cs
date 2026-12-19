using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using NUnit.Framework;

using WebWayCMS.Data.Services;

namespace WebWayCMS.Core.Tests;

[TestFixture]
public class MediaStoreRegistrationTests
{
    private static IWebWayCmsBuilder Builder(IServiceCollection services)
    {
        var builder = Substitute.For<IWebWayCmsBuilder>();
        builder.Services.Returns(services);
        return builder;
    }

    [Test]
    public void AddMediaStore_RegistersTheHostStore()
    {
        var services = new ServiceCollection();

        Builder(services).AddMediaStore<TestMediaBlobStore>();

        var descriptor = services.Single(d => d.ServiceType == typeof(IMediaBlobStore));
        Assert.Multiple(() =>
        {
            Assert.That(descriptor.ImplementationType, Is.EqualTo(typeof(TestMediaBlobStore)));
            Assert.That(descriptor.Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        });
    }

    [Test]
    public void AddMediaStore_ReturnsBuilderForChaining_AndRefusesNull()
    {
        var builder = Builder(new ServiceCollection());

        Assert.That(builder.AddMediaStore<TestMediaBlobStore>(), Is.SameAs(builder));
        Assert.That(() => ((IWebWayCmsBuilder)null!).AddMediaStore<TestMediaBlobStore>(), Throws.ArgumentNullException);
    }

    private sealed class TestMediaBlobStore : IMediaBlobStore
    {
        public Task<byte[]?> GetAsync(string hash, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public Task<bool> ExistsAsync(string hash, CancellationToken ct = default) => Task.FromResult(false);
        public Task<(bool Success, string? ErrorMessage)> PutAsync(string hash, byte[] bytes, CancellationToken ct = default)
            => Task.FromResult((true, (string?)null));
        public Task<bool> DeleteAsync(string hash, CancellationToken ct = default) => Task.FromResult(false);
    }
}
