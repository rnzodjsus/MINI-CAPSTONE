using System;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.DependencyInjection;

namespace AMRTechHub.Infrastructure;

// Enforces the same session-role gate the controllers previously checked ad hoc, but
// before the action body runs, so a forgotten check inside a new action cannot open a hole.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class RequireRoleAttribute : Attribute, IAuthorizationFilter
{
    private readonly string[] _roles;

    public RequireRoleAttribute(params string[] roles) => _roles = roles;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        string? role = context.HttpContext.Session.GetString("UserRole");
        if (!string.IsNullOrEmpty(role) && _roles.Contains(role, StringComparer.OrdinalIgnoreCase))
            return;

        if (context.HttpContext.RequestServices.GetService(typeof(ITempDataDictionaryFactory)) is ITempDataDictionaryFactory tempData)
        {
            tempData.GetTempData(context.HttpContext)["Error"] = string.IsNullOrEmpty(role)
                ? "Please sign in to continue."
                : "Your account doesn't have access to that page.";
        }

        context.Result = new RedirectToActionResult("Login", "Home", null);
    }
}
