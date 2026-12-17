using FluentAssertions;
using Player.Application.Features.HeroUseCase;
using Player.Application.Features.HeroUseCase.CreateHero;

namespace Player.Test.Features.HeroUseCase;

public sealed class CreateHeroCommandValidatorTests
{
    [Theory]
    [InlineData("Aster")]
    [InlineData("O'Rin")]
    [InlineData("Jean-Luc")]
    [InlineData("Maelle Dawn")]
    public void Validate_ValidHeroName_HasNoNameErrors(string name)
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(Guid.NewGuid(), name, "mage", Guid.NewGuid())
        );

        result.Errors.Should().NotContain(error => error.PropertyName == "Name");
    }

    [Theory]
    [InlineData("12")]
    [InlineData("A1ex")]
    [InlineData(" This name is longer than twenty four letters")]
    public void Validate_InvalidHeroName_ReturnsThePublicValidationMessage(string name)
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(Guid.NewGuid(), name, "mage", Guid.NewGuid())
        );

        result
            .Errors.Should()
            .ContainSingle(error =>
                error.PropertyName == "Name"
                && error.ErrorMessage
                    == "Hero name must contain 3 to 24 letters and may include spaces, hyphens, or apostrophes."
            );
    }

    [Fact]
    public void Validate_EmptyHeroName_ReturnsTheRequiredMessage()
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(Guid.NewGuid(), "", "mage", Guid.NewGuid())
        );

        result
            .Errors.Should()
            .ContainSingle(error =>
                error.PropertyName == "Name" && error.ErrorMessage == "Hero name is required."
            );
    }

    [Theory]
    [InlineData("warrior")]
    [InlineData("Shaman")]
    [InlineData("MAGE")]
    public void Validate_SupportedClassCode_HasNoClassCodeErrors(string classCode)
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(Guid.NewGuid(), "Aster", classCode, Guid.NewGuid())
        );

        result.Errors.Should().NotContain(error => error.PropertyName == "ClassCode");
    }

    [Fact]
    public void Validate_UnsupportedClassCode_ReturnsThePublicValidationMessage()
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(Guid.NewGuid(), "Aster", "rogue", Guid.NewGuid())
        );

        result
            .Errors.Should()
            .ContainSingle(error =>
                error.PropertyName == "ClassCode"
                && error.ErrorMessage == "Hero class must be Warrior, Shaman, or Mage."
            );
    }

    [Theory]
    [InlineData(1, "bob1", 1)]
    [InlineData(10, "dap1", 13)]
    [InlineData(5, "bald", null)]
    [InlineData(5, "BOB1", 4)]
    public void Validate_SupportedAppearance_HasNoAppearanceErrors(
        int skinTone,
        string hairStyle,
        int? hairColor
    )
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(
                Guid.NewGuid(),
                "Aster",
                "mage",
                Guid.NewGuid(),
                new HeroAppearance(skinTone, hairStyle, hairColor)
            )
        );

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("female")]
    [InlineData("male")]
    [InlineData("MALE")]
    public void Validate_SupportedGender_HasNoErrors(string gender)
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(WithAppearance(new HeroAppearance(1, "bob1", 1, gender)));

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("other")]
    public void Validate_UnsupportedGender_ReportsTheField(string gender)
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(WithAppearance(new HeroAppearance(1, "bob1", 1, gender)));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("appearance.gender");
    }

    private static CreateHeroCommand WithAppearance(HeroAppearance appearance) =>
        new(Guid.NewGuid(), "Aster", "mage", Guid.NewGuid(), appearance);

    [Theory]
    [InlineData(0, "bob1", 1, "appearance.skinTone")]
    [InlineData(11, "bob1", 1, "appearance.skinTone")]
    [InlineData(1, "mohawk", 1, "appearance.hairStyle")]
    [InlineData(1, "bob1", 0, "appearance.hairColor")]
    [InlineData(1, "dap1", null, "appearance.hairColor")]
    [InlineData(1, "bald", 3, "appearance.hairColor")]
    public void Validate_UnsupportedAppearance_ReportsTheFaultyField(
        int skinTone,
        string hairStyle,
        int? hairColor,
        string propertyName
    )
    {
        var validator = new CreateHeroCommandValidator();

        var result = validator.Validate(
            new CreateHeroCommand(
                Guid.NewGuid(),
                "Aster",
                "mage",
                Guid.NewGuid(),
                new HeroAppearance(skinTone, hairStyle, hairColor)
            )
        );

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(propertyName);
    }
}
