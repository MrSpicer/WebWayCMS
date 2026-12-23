// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System.ComponentModel.DataAnnotations;
using System.Text.Json;

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;

using WebWayCMS.Accounts.PersonalData;

namespace WebWayCMS.Presentation.Areas.Identity.Pages.Account.Manage
{
    public class DownloadPersonalDataModel : PageModel
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly SignInManager<IdentityUser> _signInManager;
        private readonly IPersonalDataService _personalData;
        private readonly ILogger<DownloadPersonalDataModel> _logger;

        public DownloadPersonalDataModel(
            UserManager<IdentityUser> userManager,
            SignInManager<IdentityUser> signInManager,
            IPersonalDataService personalData,
            ILogger<DownloadPersonalDataModel> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _personalData = personalData;
            _logger = logger;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public class InputModel
        {
            [DataType(DataType.Password)]
            public string Password { get; set; }
        }

        public IActionResult OnGet()
        {
            return NotFound();
        }

        public async Task<IActionResult> OnPostAsync(CancellationToken ct)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                return NotFound($"Unable to load user with ID '{_userManager.GetUserId(User)}'.");
            }

            if (await _userManager.HasPasswordAsync(user))
            {
                // Password re-entry counts toward lockout, like every other password check.
                var check = await _signInManager.CheckPasswordSignInAsync(user, Input?.Password ?? string.Empty, lockoutOnFailure: true);
                if (!check.Succeeded)
                {
                    TempData["StatusMessage"] = check.IsLockedOut
                        ? "Too many failed attempts. Try again later."
                        : "Incorrect password.";
                    return RedirectToPage("./PersonalData");
                }
            }

            var export = await _personalData.ExportAsync(user.Id, ct);
            if (export == null)
            {
                return NotFound($"Unable to load user with ID '{_userManager.GetUserId(User)}'.");
            }

            _logger.LogInformation("User with ID '{UserId}' exported their personal data.", user.Id);
            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Pragma"] = "no-cache";
            Response.Headers["Content-Disposition"] = "attachment; filename=PersonalData.json";
            return new FileContentResult(JsonSerializer.SerializeToUtf8Bytes(export), "application/json");
        }
    }
}
