// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;

using WebWayCMS.Accounts.PersonalData;
using WebWayCMS.Data.Models;
using WebWayCMS.Data.Services.Permissions;
using WebWayCMS.Data.Services.Users;

namespace WebWayCMS.Presentation.Areas.Identity.Pages.Account.Manage
{
    public class DeletePersonalDataModel : PageModel
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly ILogger<DeletePersonalDataModel> _logger;
        private readonly IUserAdminService _userAdmin;
        private readonly IAccessChangeRecorder _changes;
        private readonly IPersonalDataService _personalData;

        public DeletePersonalDataModel(
            UserManager<IdentityUser> userManager,
            SignInManager<IdentityUser> signInManager,
            ILogger<DeletePersonalDataModel> logger,
            IUserAdminService userAdmin,
            IAccessChangeRecorder changes = null,
            IPersonalDataService personalData = null)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _logger = logger;
            _userAdmin = userAdmin ?? throw new ArgumentNullException(nameof(userAdmin));
            _changes = changes;
            _personalData = personalData;
        }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [BindProperty]
        public InputModel Input { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public class InputModel
        {
            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Required]
            [DataType(DataType.Password)]
            public string Password { get; set; }
        }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public bool RequirePassword { get; set; }

        public async Task<IActionResult> OnGet()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound($"Unable to load user with ID '{_userManager.GetUserId(User)}'.");
            }

            RequirePassword = await _userManager.HasPasswordAsync(user);
            return Page();
        }

        public async Task<IActionResult> OnPostAsync(CancellationToken ct)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound($"Unable to load user with ID '{_userManager.GetUserId(User)}'.");
            }

            RequirePassword = await _userManager.HasPasswordAsync(user);
            if (RequirePassword)
            {
                // Counts toward lockout, like every other password re-entry: a stolen session can't guess forever.
                var check = await _signInManager.CheckPasswordSignInAsync(user, Input.Password, lockoutOnFailure: true);
                if (!check.Succeeded)
                {
                    ModelState.AddModelError(string.Empty, check.IsLockedOut
                        ? "Too many failed attempts. Try again later."
                        : "Incorrect password.");
                    return Page();
                }
            }

            // Never leave the site without an active Admin (the same guard as an admin delete).
            var allowed = await _userAdmin.CanSelfDeleteAsync(user.Id);
            if (!allowed.Success)
            {
                ModelState.AddModelError(string.Empty, allowed.ErrorMessage);
                return Page();
            }

            var roles = await _userAdmin.ListRolesEverywhereAsync(user.Id);
            var userId = await _userManager.GetUserIdAsync(user);
            if (_personalData != null)
            {
                var erased = await _personalData.EraseAsync(userId, ct);
                if (!erased.Success && !erased.Pending)
                {
                    ModelState.AddModelError(string.Empty, erased.ErrorMessage ?? "The account could not be erased.");
                    return Page();
                }
            }
            else
            {
                var result = await _userManager.DeleteAsync(user);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"Unexpected error occurred deleting user.");
                }
            }
            if (roles.Count > 0)
                _changes?.Record(AccessChange.UserRoles(userId, PermissionRuleScope.System, null, roles, []));

            await _signInManager.SignOutAsync();

            _logger.LogInformation("User with ID '{UserId}' deleted themselves.", userId);

            return Redirect("~/");
        }
    }
}
