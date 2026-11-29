using Shouldly;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Tests.Clips;

public sealed class ClipTests
{
    private static readonly DateTimeOffset Made = new(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);

    private static Clip NewClip(int views = 10, DateTimeOffset? now = null) =>
        Clip.FromTwitch(ClipKinds.Clip, "AwkwardHelplessSalamander", "Quota or divorce", null, "Lethal Company", "pixelpanda_", Made, 28,
            views, "https://clips.test/thumb.jpg", "https://clips.twitch.tv/AwkwardHelplessSalamander", "2201", null, now ?? Made.AddHours(2));

    [Fact]
    public void New_clips_start_as_processing()
    {
        var clip = NewClip();

        clip.HubStatus.ShouldBe(ClipStatuses.Processing);
        clip.Kind.ShouldBe(ClipKinds.Clip);
        clip.ViewCount.ShouldBe(10);
    }

    [Fact]
    public void Sync_keeps_the_review_status()
    {
        var clip = NewClip();
        clip.SetStatus(ClipStatuses.Draft);

        clip.ApplySync("Quota or divorce (again)", 75, "https://clips.test/thumb2.jpg", null, "Lethal Company", Made.AddHours(5));

        clip.HubStatus.ShouldBe(ClipStatuses.Draft);
        clip.ViewCount.ShouldBe(75);
        clip.Title.ShouldBe("Quota or divorce (again)");
        clip.LastSyncedAt.ShouldBe(Made.AddHours(5));
    }

    [Fact]
    public void Views_in_the_first_24_hours_freeze_after_a_day()
    {
        var clip = NewClip(views: 10, now: Made.AddHours(2));

        clip.ApplySync(clip.Title, 50, clip.ThumbnailUrl, null, clip.GameName, Made.AddHours(20));
        clip.ApplySync(clip.Title, 90, clip.ThumbnailUrl, null, clip.GameName, Made.AddHours(30));

        clip.ViewsFirst24h.ShouldBe(50);
        clip.ViewCount.ShouldBe(90);
    }

    [Fact]
    public void A_clip_first_seen_after_a_day_has_no_first_day_count()
    {
        NewClip(views: 400, now: Made.AddDays(3)).ViewsFirst24h.ShouldBe(0);
    }

    [Theory]
    [InlineData(ClipStatuses.Processing)]
    [InlineData("deleted")]
    public void Processing_cannot_be_set_by_hand(string status)
    {
        var clip = NewClip();

        Should.Throw<DomainValidationException>(() => clip.SetStatus(status)).Message.ShouldBe("Choose Published, Draft or Archived");
    }

    [Fact]
    public void The_team_can_publish_draft_or_archive()
    {
        var clip = NewClip();
        foreach (var status in ClipStatuses.Settable)
        {
            clip.SetStatus(status);
            clip.HubStatus.ShouldBe(status);
        }
    }

    [Fact]
    public void An_uploaded_clip_starts_as_draft_and_is_served_by_the_hub()
    {
        var clip = Clip.FromUpload("Cake fail", "Tijme", 28, Made);

        clip.Kind.ShouldBe(ClipKinds.Upload);
        clip.HubStatus.ShouldBe(ClipStatuses.Draft);
        clip.TwitchId.ShouldBe($"upload:{clip.Id}");
        clip.Url.ShouldBe($"/api/clips/{clip.Id}/media");
        clip.CreatorName.ShouldBe("Tijme");
        clip.DurationSec.ShouldBe(28);
        clip.CreatedAtTwitch.ShouldBe(Made);
    }
}
