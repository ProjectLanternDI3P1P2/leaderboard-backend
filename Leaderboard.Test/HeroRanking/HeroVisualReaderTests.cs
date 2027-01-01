using Grpc.Core;
using Leaderboard.Application.Features.HeroRanking;
using Leaderboard.Infrastructure.ExternalServices;
using Moq;
using Player.Contracts.V1;
using Reward.Contracts.V1;

namespace Leaderboard.Test.HeroRanking;

public sealed class HeroVisualReaderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadAsync_LoadsEachHeroOnceAndReturnsOnlyCosmeticFields()
    {
        string hero = Guid.NewGuid().ToString();
        var player = PlayerReturning(
            new HeroAppearanceReply
            {
                HeroId = hero,
                Gender = "male",
                SkinTone = 8,
                HairStyle = "dap1",
                HairColor = 4,
            }
        );
        var item = new EquippedItem
        {
            ItemInstanceId = Guid.NewGuid().ToString(),
            Type = "TWO_HANDED_SWORD",
            Name = "Moonblade",
            Rarity = "RARE",
            VisualKey = "twinblade",
        };
        var rewards = new Mock<RewardInventoryService.RewardInventoryServiceClient>();
        rewards
            .Setup(client =>
                client.GetActiveEquipmentAsync(
                    It.Is<GetActiveEquipmentRequest>(request => request.HeroId == hero),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                Reply(
                    new ActiveEquipmentReply
                    {
                        HeroId = hero,
                        Slots =
                        {
                            new ActiveEquipmentSlot { EquippedItem = item },
                            new ActiveEquipmentSlot { EquippedItem = item },
                            new ActiveEquipmentSlot(),
                        },
                    }
                )
            );

        var result = await new HeroVisualReader(player.Object, rewards.Object).ReadAsync(
            [hero, "demo-hero", hero],
            Token
        );

        var visual = Assert.Single(result).Value;
        Assert.Equal(new PublicHeroAppearance("male", 8, "dap1", 4), visual.Appearance);
        Assert.Equal(
            new PublicHeroEquipmentItem(item.Type, item.Name, item.Rarity)
            {
                VisualKey = item.VisualKey,
            },
            Assert.Single(visual.Equipment!)
        );
        player.Verify(
            client =>
                client.GetHeroAppearanceAsync(
                    It.Is<GetHeroAppearanceRequest>(request => request.HeroId == hero),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(StatusCode.NotFound, true)]
    [InlineData(StatusCode.Unavailable, false)]
    public async Task ReadAsync_DistinguishesEmptyEquipmentFromAnUnavailableService(
        StatusCode status,
        bool isEmpty
    )
    {
        string hero = Guid.NewGuid().ToString();
        var player = PlayerReturning(
            new HeroAppearanceReply
            {
                HeroId = hero,
                SkinTone = 3,
                HairStyle = "bald",
            }
        );
        var rewards = new Mock<RewardInventoryService.RewardInventoryServiceClient>();
        rewards
            .Setup(client =>
                client.GetActiveEquipmentAsync(
                    It.IsAny<GetActiveEquipmentRequest>(),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Throws(new RpcException(new Status(status, "test")));

        var result = await new HeroVisualReader(player.Object, rewards.Object).ReadAsync(
            [hero],
            Token
        );

        Assert.Null(result[hero].Appearance.HairColor);
        if (isEmpty)
            Assert.Empty(result[hero].Equipment!);
        else
            Assert.Null(result[hero].Equipment);
    }

    [Fact]
    public async Task ReadAsync_DiscardsAppearanceForADifferentHero()
    {
        var player = PlayerReturning(
            new HeroAppearanceReply { HeroId = Guid.NewGuid().ToString() }
        );
        var reader = new HeroVisualReader(player.Object);
        Assert.Empty(await reader.ReadAsync([Guid.NewGuid().ToString()], Token));
    }

    private static Mock<PlayerHeroService.PlayerHeroServiceClient> PlayerReturning(
        HeroAppearanceReply response
    )
    {
        var player = new Mock<PlayerHeroService.PlayerHeroServiceClient>();
        player
            .Setup(client =>
                client.GetHeroAppearanceAsync(
                    It.IsAny<GetHeroAppearanceRequest>(),
                    null,
                    It.IsAny<DateTime?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(Reply(response));
        return player;
    }

    private static AsyncUnaryCall<T> Reply<T>(T response) =>
        new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { }
        );
}
