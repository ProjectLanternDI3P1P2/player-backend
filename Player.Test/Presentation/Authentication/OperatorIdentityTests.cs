using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Player.Domain.Exceptions;
using Player.Presentation.Authentication;

namespace Player.Test.Presentation.Authentication;

public sealed class OperatorIdentityTests
{
    [Fact]
    public void Resolve_KeycloakRealmAccessJson_ReturnsTheOperator()
    {
        HttpContext context = Context(
            "ops-1",
            """{"roles":["default-roles-lantern","player-ops"]}"""
        );

        OperatorIdentity.Resolve(context).Should().Be("ops-1");
    }

    [Fact]
    public void Resolve_CommaSeparatedRoles_ReturnsTheOperator()
    {
        HttpContext context = Context("ops-1", "player, player-ops");

        OperatorIdentity.Resolve(context).Should().Be("ops-1");
    }

    [Fact]
    public void Resolve_JsonArray_ReturnsTheOperator()
    {
        HttpContext context = Context("ops-1", """["player-ops"]""");

        OperatorIdentity.Resolve(context).Should().Be("ops-1");
    }

    [Fact]
    public void Resolve_WithoutUserId_ThrowsUnauthorized()
    {
        HttpContext context = Context(null, "player-ops");

        Action act = () => OperatorIdentity.Resolve(context);

        act.Should().Throw<UnauthorizedException>();
    }

    [Fact]
    public void Resolve_WithoutRoles_ThrowsForbidden()
    {
        HttpContext context = Context("ops-1", null);

        Action act = () => OperatorIdentity.Resolve(context);

        act.Should().Throw<ForbiddenException>();
    }

    [Fact]
    public void Resolve_GenericPlayerRole_ThrowsForbidden()
    {
        HttpContext context = Context("ops-1", """{"roles":["player"]}""");

        Action act = () => OperatorIdentity.Resolve(context);

        act.Should().Throw<ForbiddenException>();
    }

    [Fact]
    public void Resolve_RoleWithAnotherCase_ThrowsForbidden()
    {
        HttpContext context = Context("ops-1", "PLAYER-OPS");

        Action act = () => OperatorIdentity.Resolve(context);

        act.Should().Throw<ForbiddenException>();
    }

    [Fact]
    public void Resolve_MalformedJson_ThrowsForbidden()
    {
        HttpContext context = Context("ops-1", """{"roles":""");

        Action act = () => OperatorIdentity.Resolve(context);

        act.Should().Throw<ForbiddenException>();
    }

    private static HttpContext Context(string? userId, string? roles)
    {
        var context = new DefaultHttpContext();
        if (userId is not null)
            context.Request.Headers["X-User-Id"] = userId;
        if (roles is not null)
            context.Request.Headers["X-Roles"] = roles;
        return context;
    }
}
