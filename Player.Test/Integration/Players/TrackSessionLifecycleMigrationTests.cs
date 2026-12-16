using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Player.Infrastructure.Persistence;

namespace Player.Test.Integration.Players;

/// <summary>
/// Plays the TrackSessionLifecycle migration on a throw-away database holding sessions written
/// by the previous schema, so that existing rows are proven to move to the new catalogue.
/// </summary>
[Collection(PlayerEndpointCollection.Name)]
public sealed class TrackSessionLifecycleMigrationTests(PlayerEndpointFixture fixture)
    : IAsyncLifetime
{
    private const string PreviousMigration = "20261215173350_HeroDungeonProgression";
    private const string Migration = "20261216081232_TrackSessionLifecycle";

    private static readonly Guid StartedSession = Guid.Parse(
        "11111111-1111-1111-1111-111111111111"
    );
    private static readonly Guid LostSession = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid FailedSession = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid LobbySession = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid LegacyInsert = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly string _database = $"migration_{Guid.NewGuid():N}";
    private string _connectionString = string.Empty;
    private PlayerDbContext _context = null!;
    private IMigrator _migrator = null!;

    public async ValueTask InitializeAsync()
    {
        _connectionString = ConnectionStringFor(_database);
        await ExecuteAsync(ConnectionStringFor("postgres"), $"CREATE DATABASE \"{_database}\"");
        _context = new PlayerDbContext(
            new DbContextOptionsBuilder<PlayerDbContext>().UseNpgsql(_connectionString).Options
        );
        _migrator = _context.GetService<IMigrator>();
        await _migrator.MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);
        await SeedPreviousSchemaAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _context.DisposeAsync();
        await ExecuteAsync(
            ConnectionStringFor("postgres"),
            $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)"
        );
    }

    [Fact]
    public async Task Up_FoldsStartedIntoActiveAndTurnsRecordedDefeatsIntoDefeated()
    {
        await MigrateUpAsync();

        (await StatusesAsync())
            .Should()
            .BeEquivalentTo(
                new Dictionary<Guid, string>
                {
                    [StartedSession] = "Active",
                    [LostSession] = "Defeated",
                    [FailedSession] = "Failed",
                    [LobbySession] = "Lobby",
                }
            );
        (await TransitionTargetsAsync(StartedSession)).Should().Equal("Lobby", "Active");
        (await TransitionTargetsAsync(LostSession)).Should().Equal("Lobby", "Active", "Defeated");
    }

    [Fact]
    public async Task Up_DatesExistingSessionsFromTheirFirstTransition()
    {
        await MigrateUpAsync();

        (await CreatedAtAsync(StartedSession))
            .Should()
            .Be(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        (await CreatedAtAsync(LobbySession))
            .Should()
            .BeAfter(
                DateTimeOffset.UtcNow.AddMinutes(-5),
                "a session without history is dated now"
            );
    }

    [Fact]
    public async Task Up_KeepsInsertsThatDoNotWriteCreatedAtWorkingDuringARollingDeployment()
    {
        await MigrateUpAsync();

        await ExecuteAsync(
            _connectionString,
            $"""
            INSERT INTO game_session (id, creator_player_id, status, mode, progression_recorded)
            VALUES ('{LegacyInsert}', gen_random_uuid(), 'Lobby', 'Solo', false)
            """
        );

        (await CreatedAtAsync(LegacyInsert)).Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Up_OnADatabaseThatAlreadyHasTheColumn_StillSucceeds()
    {
        // A preview database may have played an earlier version of this change.
        await ExecuteAsync(
            _connectionString,
            "ALTER TABLE game_session ADD COLUMN created_at timestamp with time zone NOT NULL DEFAULT now()"
        );

        Func<Task> migrate = MigrateUpAsync;

        await migrate.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Down_RestoresTheStatusesThePreviousVersionKnows()
    {
        await MigrateUpAsync();

        await _migrator.MigrateAsync(PreviousMigration, TestContext.Current.CancellationToken);

        (await StatusesAsync())[LostSession].Should().Be("Failed");
        (await TransitionTargetsAsync(LostSession)).Should().Equal("Lobby", "Active", "Failed");
    }

    private Task MigrateUpAsync() =>
        _migrator.MigrateAsync(Migration, TestContext.Current.CancellationToken);

    // Pooling is off so that dropping the database never meets an idle pooled connection.
    private string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = database,
            Pooling = false,
        }.ConnectionString;

    private Task SeedPreviousSchemaAsync() =>
        ExecuteAsync(
            _connectionString,
            $"""
            INSERT INTO game_session (id, creator_player_id, status, mode, progression_recorded, termination_reason, started_at, last_active_at) VALUES
              ('{StartedSession}', gen_random_uuid(), 'Started', 'Solo', false, NULL, '2026-12-01 10:05+00', '2026-12-01 10:30+00'),
              ('{LostSession}', gen_random_uuid(), 'Failed', 'Solo', true, 'Defeat', '2026-12-02 10:05+00', '2026-12-02 11:00+00'),
              ('{FailedSession}', gen_random_uuid(), 'Failed', 'Solo', true, 'DungeonFailure', '2026-12-03 10:05+00', '2026-12-03 11:00+00'),
              ('{LobbySession}', gen_random_uuid(), 'Lobby', 'Solo', false, NULL, NULL, NULL);
            INSERT INTO game_session_transition (id, session_id, source_status, target_status, cause, actor, occurred_at) VALUES
              (gen_random_uuid(), '{StartedSession}', 'None', 'Lobby', 'LobbyCreated', 'player', '2026-12-01 10:00+00'),
              (gen_random_uuid(), '{StartedSession}', 'Lobby', 'Started', 'DungeonRunCreated', 'dungeon', '2026-12-01 10:05+00'),
              (gen_random_uuid(), '{LostSession}', 'None', 'Lobby', 'LobbyCreated', 'player', '2026-12-02 10:00+00'),
              (gen_random_uuid(), '{LostSession}', 'Lobby', 'Active', 'DungeonRunCreated', 'dungeon', '2026-12-02 10:05+00'),
              (gen_random_uuid(), '{LostSession}', 'Active', 'Failed', 'Defeat', 'dungeon', '2026-12-02 11:00+00');
            """
        );

    private async Task<Dictionary<Guid, string>> StatusesAsync() =>
        (
            await QueryAsync("SELECT id, status FROM game_session", r =>
                (r.GetGuid(0), r.GetString(1))
            )
        ).ToDictionary(row => row.Item1, row => row.Item2);

    private async Task<List<string>> TransitionTargetsAsync(Guid sessionId) =>
        await QueryAsync(
            $"SELECT target_status FROM game_session_transition WHERE session_id = '{sessionId}' ORDER BY occurred_at",
            r => r.GetString(0)
        );

    private async Task<DateTimeOffset> CreatedAtAsync(Guid id) =>
        (
            await QueryAsync(
                $"SELECT created_at FROM game_session WHERE id = '{id}'",
                r => new DateTimeOffset(r.GetDateTime(0), TimeSpan.Zero)
            )
        ).Single();

    private async Task<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> read)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        var rows = new List<T>();
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(read(reader));
        return rows;
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
