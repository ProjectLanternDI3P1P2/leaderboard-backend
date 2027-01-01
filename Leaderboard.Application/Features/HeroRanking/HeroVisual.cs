namespace Leaderboard.Application.Features.HeroRanking;

/// <summary>The fields needed to draw a public hero and its worn items.</summary>
public sealed record HeroVisual(
    PublicHeroAppearance Appearance,
    IReadOnlyList<PublicHeroEquipmentItem>? Equipment
);

public sealed record PublicHeroAppearance(
    string? Gender,
    int SkinTone,
    string HairStyle,
    int? HairColor
);

public sealed record PublicHeroEquipmentItem(string Type, string Name, string Rarity)
{
    public string VisualKey { get; init; } = string.Empty;
}
