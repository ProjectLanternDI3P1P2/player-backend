using System.Text.Json.Serialization;

namespace Player.Presentation.DTO;

public sealed record RenameHeroRequest([property: JsonRequired] string Name);
