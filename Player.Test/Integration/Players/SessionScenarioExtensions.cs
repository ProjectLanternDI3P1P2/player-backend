using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Player.Application.Features.GameSessionUseCase;
using Player.Application.Features.GameSessionUseCase.CreateSoloLobby;
using Player.Domain.Entities;
using Player.Domain.Enums;

namespace Player.Test.Integration.Players;

/// <summary>Seeding and session helpers shared by the integration tests on game sessions.</summary>
internal static class SessionScenarioExtensions
{
    /// <summary>Seeds a player owning a single hero. <paramref name="prefix"/> keeps the data readable.</summary>
    public static async Task<(Guid PlayerId, Guid HeroId)> SeedHeroAsync(
        this PlayerEndpointFixture fixture,
        string prefix
    )
    {
        Guid playerId = Guid.NewGuid();
        Guid heroId = Guid.NewGuid();
        string classCode = $"{prefix}-{heroId:N}";
        await fixture.SeedAsync(context =>
        {
            context.Players.Add(
                new Player.Domain.Entities.Player
                {
                    Id = playerId,
                    DisplayName = $"{prefix}-player",
                    AccountStatus = "Active",
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            context.HeroClasses.Add(
                new HeroClass
                {
                    Code = classCode,
                    Label = "Mage",
                    BaseHealth = 45,
                }
            );
            context.Heroes.Add(
                new Hero
                {
                    Id = heroId,
                    PlayerId = playerId,
                    ClassCode = classCode,
                    Name = "Merlin",
                    Level = 1,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            return Task.CompletedTask;
        });
        return (playerId, heroId);
    }

    public static Task<GameSessionSnapshot> CreateLobbyAsync(
        this PlayerEndpointFixture fixture,
        Guid playerId,
        Guid heroId
    ) =>
        fixture.InScopeAsync(services =>
            services
                .GetRequiredService<ISender>()
                .Send<GameSessionSnapshot>(
                    new CreateSoloLobbyCommand(playerId, heroId, null, Guid.NewGuid())
                )
        );
}
