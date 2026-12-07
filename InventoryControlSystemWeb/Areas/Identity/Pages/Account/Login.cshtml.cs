// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.


using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using InventoryControlSystemWeb.Data;
using InventoryControlSystemWeb.Services;
using System.DirectoryServices.Protocols;

namespace InventoryControlSystemWeb.Areas.Identity.Pages.Account;

public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<LoginModel> _logger;
    private readonly ActiveDirectoryService _activeDirectoryService;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public LoginModel(
        SignInManager<ApplicationUser> signInManager,
        ILogger<LoginModel> logger,
        ActiveDirectoryService activeDirectoryService,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        _signInManager = signInManager;
        _logger = logger;
        _activeDirectoryService = activeDirectoryService;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    [BindProperty]
    public InputModel Input { get; set; } = default!;

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    public IList<AuthenticationScheme>? ExternalLogins { get; set; }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    public string? ReturnUrl { get; set; }

    /// <summary>
    ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
    ///     directly from your code. This API may change or be removed in future releases.
    /// </summary>
    [TempData]
    public string? ErrorMessage { get; set; }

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
        [EmailAddress]
        public string Email { get; set; } = default!;

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = default!;

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [Display(Name = "Remember me?")]
        public bool RememberMe { get; set; }
    }

    public async Task OnGetAsync(string? returnUrl = null)
    {
        if (!string.IsNullOrEmpty(ErrorMessage))
        {
            ModelState.AddModelError(string.Empty, ErrorMessage);
        }

        returnUrl ??= Url.Content("~/");

        // Clear the existing external cookie to ensure a clean login process
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

        ReturnUrl = returnUrl;
    }

    
public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
{
    returnUrl ??= Url.Content("~/");

    ExternalLogins = (await _signInManager
        .GetExternalAuthenticationSchemesAsync()).ToList();

    if (!ModelState.IsValid)
        return Page();

    try
    {
        // 1. Authenticate against Active Directory
        var adUser = _activeDirectoryService.AuthenticateAndGetGroups(
            Input.Email,
            Input.Password);

        // 2. Map AD Security Group to application role
        var role = MapAdGroupToRole(adUser.Groups);

        if (role == null)
        {
            ModelState.AddModelError(string.Empty,
                "Your account must belong to exactly one approved Inventory Security Group.");
            return Page();
        }

        // 3. Find existing SQL Identity user
        var user = await _userManager.FindByNameAsync(
            adUser.UserPrincipalName);

        user ??= await _userManager.FindByEmailAsync(
            adUser.UserPrincipalName);

        user ??= await _userManager.FindByNameAsync(
            adUser.UserName);

        // 4. Create user if not found
        if (user == null)
        {
            user = new ApplicationUser
            {
                UserName = adUser.UserPrincipalName,
                Email = adUser.UserPrincipalName,
                Name = string.IsNullOrWhiteSpace(adUser.DisplayName)
                    ? adUser.UserName
                    : adUser.DisplayName
            };

            var createResult = await _userManager.CreateAsync(user);

            if (!createResult.Succeeded)
            {
                foreach (var error in createResult.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);

                return Page();
            }
        }

        // 5. Create application role if necessary
        if (!await _roleManager.RoleExistsAsync(role))
        {
            var roleResult = await _roleManager.CreateAsync(
                new IdentityRole(role));

            if (!roleResult.Succeeded)
            {
                ModelState.AddModelError(string.Empty,
                    "Unable to create application role.");
                return Page();
            }
        }

        // 6. Synchronize application roles with AD membership
        var managedRoles = new[]
        {
            "Admin",
            "Manager",
            "Staff",
            "ReadOnly"
        };

        var currentRoles = await _userManager.GetRolesAsync(user);

        var outdatedRoles = currentRoles
            .Where(r => managedRoles.Contains(
                r, StringComparer.OrdinalIgnoreCase))
            .Where(r => !r.Equals(
                role, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (outdatedRoles.Count > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(
                user, outdatedRoles);

            if (!removeResult.Succeeded)
            {
                ModelState.AddModelError(string.Empty,
                    "Unable to update application roles.");
                return Page();
            }
        }

        if (!currentRoles.Any(r => r.Equals(
            role, StringComparison.OrdinalIgnoreCase)))
        {
            var addResult = await _userManager.AddToRoleAsync(user, role);

            if (!addResult.Succeeded)
            {
                ModelState.AddModelError(string.Empty,
                    "Unable to assign application role.");
                return Page();
            }
        }

        // 7. Create authenticated session
        await _signInManager.SignInAsync(user, Input.RememberMe);

        _logger.LogInformation(
            "AD user {Username} logged in with role {Role}.",
            adUser.UserName, role);

        return LocalRedirect(returnUrl);
    }
    catch (System.DirectoryServices.Protocols.LdapException ex)
    {
        _logger.LogWarning(ex,
            "Active Directory authentication failed.");

        ModelState.AddModelError(string.Empty,
            "Invalid AD credentials or directory unavailable.");

        return Page();
    }
    catch (InvalidOperationException ex)
    {
        _logger.LogWarning(ex,
            "Active Directory user lookup failed.");

        ModelState.AddModelError(string.Empty,
            "Unable to find your Active Directory account.");

        return Page();
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Unexpected AD login error.");

        ModelState.AddModelError(string.Empty,
            "An error occurred during login.");

        return Page();
    }
}

private static string? MapAdGroupToRole(List<string> groups)
{
    var mapping = new Dictionary<string, string>(
        StringComparer.OrdinalIgnoreCase)
    {
        { "GG_Inventory_Admins", "Admin" },
        { "GG_Inventory_Managers", "Manager" },
        { "GG_Inventory_Staff", "Staff" },
        { "GG_Inventory_ReadOnly", "ReadOnly" }
    };

    var matchedRoles = groups
        .Select(groupDn =>
        {
            var cn = groupDn.Split(',')[0];

            if (cn.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                cn = cn.Substring(3);

            return mapping.TryGetValue(cn, out var role)
                ? role
                : null;
        })
        .Where(role => role != null)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    return matchedRoles.Count == 1
        ? matchedRoles[0]
        : null;
}

       
}
