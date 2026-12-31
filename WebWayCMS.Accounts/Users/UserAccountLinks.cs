using WebWayCMS.Hosting;

namespace WebWayCMS.Users;

/// <summary>
/// Builds the links on the configured public base URL (<see cref="IPublicUrlBuilder"/>), the same origin the
/// Register / ForgotPassword pages put in their emails — never the request's <c>Host</c> header.
/// </summary>
public sealed class UserAccountLinks : IUserAccountLinks
{
    internal const string AccountPath = "/Identity/Account/";

    private readonly IPublicUrlBuilder _urls;

    public UserAccountLinks(IPublicUrlBuilder urls)
    {
        _urls = urls ?? throw new ArgumentNullException(nameof(urls));
    }

    public string ConfirmEmail(string userId, string code) =>
        Build("ConfirmEmail", ("userId", userId), ("code", code));

    public string ResetPassword(string code) =>
        Build("ResetPassword", ("code", code));

    public string AcceptInvitation(string userId, string code) =>
        Build("AcceptInvitation", ("userId", userId), ("code", code));

    private string Build(string page, params (string Name, string Value)[] query)
    {
        var queryString = string.Join("&", query.Select(q => $"{q.Name}={Uri.EscapeDataString(q.Value)}"));
        return _urls.AbsoluteForAdmin($"{AccountPath}{page}?{queryString}");
    }
}
