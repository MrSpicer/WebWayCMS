using System.Xml.Linq;

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Logging;

using WebWayCMS.Data.DbContexts;
using WebWayCMS.Data.Services.Tenancy;

namespace WebWayCMS.Startup;

/// <summary>
/// The Data Protection key ring in the main database, whichever tenant's work asks for it first. The content context
/// otherwise opens the current tenant's database, whose stored connection string can't be read without these keys.
/// </summary>
internal sealed class CmsKeyRepository(IServiceProvider services, ILoggerFactory loggers)
    : EntityFrameworkCoreXmlRepository<CmsDbContext>(services, loggers), IXmlRepository
{
    public override IReadOnlyCollection<XElement> GetAllElements()
    {
        using var tenant = TenantOverrideScope.Use(TenantDefaults.DefaultTenantId);
        return base.GetAllElements();
    }

    // Not virtual in the base class: implementing the interface again is what makes the key manager call this one.
    public new void StoreElement(XElement element, string friendlyName)
    {
        using var tenant = TenantOverrideScope.Use(TenantDefaults.DefaultTenantId);
        base.StoreElement(element, friendlyName);
    }
}
