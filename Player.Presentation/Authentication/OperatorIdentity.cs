using System.Text.Json;
using Microsoft.Extensions.Primitives;
using Player.Application.Features.GameSessionUseCase.RepairStuckSession;
using Player.Domain.Exceptions;

namespace Player.Presentation.Authentication;

/// <summary>
/// US-PLAYER-18. Identity of an operator asserted by the gateway (ADR-GLOB-004). Never touches
/// the database: unlike CurrentPlayerResolver, an operator is never created as a player.
/// X-Roles carries the Keycloak realm_access claim as JSON ({"roles":[...]}); a JSON array or
/// a comma-separated list are accepted too. Role names are compared exactly.
/// </summary>
public static class OperatorIdentity
{
    public const string OpsRole = "player-ops";
    public const string ItemKey = "Player.OperatorUserId";
    private const string UserIdHeader = "X-User-Id";
    private const string RolesHeader = "X-Roles";

    public static string Resolve(HttpContext context)
    {
        string userId = context.Request.Headers[UserIdHeader].FirstOrDefault()?.Trim() ?? "";
        if (
            string.IsNullOrWhiteSpace(userId)
            || userId.Length > RepairStuckSessionCommand.MaxOperatorUserIdLength
        )
        {
            throw new UnauthorizedException(
                "The authenticated user identity is missing or invalid."
            );
        }

        if (!ParseRoles(context.Request.Headers[RolesHeader]).Contains(OpsRole))
        {
            throw new ForbiddenException($"The '{OpsRole}' role is required.");
        }

        return userId;
    }

    /// <summary>The operator stored by <see cref="OpsRoleRequiredAttribute"/>.</summary>
    public static string GetResolved(HttpContext context) =>
        context.Items[ItemKey] as string
        ?? throw new InvalidOperationException(
            "The operator identity is resolved by OpsRoleRequiredAttribute."
        );

    public static IReadOnlySet<string> ParseRoles(StringValues headerValues)
    {
        var roles = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? value in headerValues)
        {
            if (string.IsNullOrWhiteSpace(value))
                continue;

            string trimmed = value.Trim();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                AddJsonRoles(trimmed, roles);
                continue;
            }

            foreach (
                string role in trimmed.Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                )
            )
            {
                roles.Add(role);
            }
        }

        return roles;
    }

    private static void AddJsonRoles(string json, HashSet<string> roles)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            JsonElement array =
                root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("roles", out JsonElement nested)
                    ? nested
                    : root;
            if (array.ValueKind != JsonValueKind.Array)
                return;

            foreach (JsonElement item in array.EnumerateArray())
            {
                if (
                    item.ValueKind == JsonValueKind.String
                    && item.GetString()?.Trim() is { Length: > 0 } role
                )
                {
                    roles.Add(role);
                }
            }
        }
        catch (JsonException)
        {
            // A malformed header grants no role.
        }
    }
}
