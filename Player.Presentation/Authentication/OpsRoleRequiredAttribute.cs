using Microsoft.AspNetCore.Mvc.Filters;

namespace Player.Presentation.Authentication;

/// <summary>
/// Least privilege for operator endpoints: runs before model binding validation, so a caller
/// without identity gets 401 and a caller without the player-ops role gets 403 (both mapped
/// by ExceptionHandlingMiddleware), whatever the body.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class OpsRoleRequiredAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        context.HttpContext.Items[OperatorIdentity.ItemKey] = OperatorIdentity.Resolve(
            context.HttpContext
        );
    }
}
