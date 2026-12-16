using FluentAssertions;
using Player.Application.Features.GameSessionUseCase.RepairStuckSession;

namespace Player.Test.Features.GameSessionUseCase;

public sealed class RepairStuckSessionCommandValidatorTests
{
    private readonly RepairStuckSessionCommandValidator _validator = new();

    [Fact]
    public void Validate_ValidReason_IsValid()
    {
        var result = _validator.Validate(Command(new string('a', 84)));

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyOrBlankReason_IsInvalid(string? reason)
    {
        var result = _validator.Validate(Command(reason));

        result.Errors.Should().ContainSingle(error => error.PropertyName == "Reason");
    }

    [Fact]
    public void Validate_ReasonTooLong_IsInvalid()
    {
        var result = _validator.Validate(Command(new string('a', 85)));

        result.Errors.Should().ContainSingle(error => error.PropertyName == "Reason");
    }

    [Fact]
    public void Validate_ReasonWithLineBreak_IsInvalid()
    {
        var result = _validator.Validate(Command("a\nb"));

        result.Errors.Should().ContainSingle(error => error.PropertyName == "Reason");
    }

    [Fact]
    public void Validate_OperatorUserIdTooLong_IsInvalid()
    {
        var result = _validator.Validate(Command("Dungeon outage", new string('o', 92)));

        result.Errors.Should().ContainSingle(error => error.PropertyName == "OperatorUserId");
    }

    private static RepairStuckSessionCommand Command(
        string? reason,
        string operatorUserId = "ops-1"
    ) => new(Guid.NewGuid(), operatorUserId, reason);
}
