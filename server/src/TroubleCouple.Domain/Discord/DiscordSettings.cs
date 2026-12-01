using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Discord;

public sealed record DiscordNotificationUpdate(
    bool OnGoLive, bool OnScheduleChange, bool OnClipViews, bool OnRaid, string? GoLiveChannelId, string Mention, string Template, string WelcomeTemplate,
    string? ScheduleChannelId = null, string? ClipChannelId = null, string? WelcomeChannelId = null, string? LogChannelId = null,
    string? SessionChannelId = null);

/// <summary>What TC Bot posts and where (database.md §3.7, one row). Channel ids are Discord snowflakes.</summary>
public sealed class DiscordNotificationSettings : IAuditable
{
    public static readonly Guid SeedId = Guid.Parse("019ad000-0000-7000-8000-000000000001");

    private DiscordNotificationSettings()
    {
    }

    public Guid Id { get; private set; } = SeedId;

    public bool OnGoLive { get; private set; } = true;

    public bool OnScheduleChange { get; private set; } = true;

    public bool OnClipViews { get; private set; } = true;

    public bool OnRaid { get; private set; }

    public string? GoLiveChannelId { get; private set; }

    public string? ScheduleChannelId { get; private set; }

    public string? ClipChannelId { get; private set; }

    public string? WelcomeChannelId { get; private set; }

    /// <summary>Bot test messages, bot log and AutoMod alerts (B6: #mod-log).</summary>
    public string? LogChannelId { get; private set; }

    /// <summary>Gaming session posts with Join / Leave buttons (default #looking-for-group, open-decisions §0).</summary>
    public string? SessionChannelId { get; private set; }

    public string Mention { get; private set; } = DiscordMention.None;

    public string Template { get; private set; } = DiscordTemplate.DefaultGoLive;

    public string WelcomeTemplate { get; private set; } = DiscordTemplate.DefaultWelcome;

    /// <summary>The one weekly #stream-schedule message the bot edits.</summary>
    public string? ScheduleMessageId { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static DiscordNotificationSettings Default() => new();

    public DiscordNotificationUpdate ToUpdate() =>
        new(OnGoLive, OnScheduleChange, OnClipViews, OnRaid, GoLiveChannelId, Mention, Template, WelcomeTemplate, ScheduleChannelId, ClipChannelId, WelcomeChannelId, LogChannelId, SessionChannelId);

    public void Update(DiscordNotificationUpdate u)
    {
        var template = DiscordTemplate.Require(u.Template, DiscordTemplate.Variables, "template");
        var welcome = DiscordTemplate.Require(u.WelcomeTemplate, DiscordTemplate.WelcomeVariables, "welcomeTemplate");
        var mention = DiscordMention.Parse(u.Mention).Value;
        (OnGoLive, OnScheduleChange, OnClipViews, OnRaid) = (u.OnGoLive, u.OnScheduleChange, u.OnClipViews, u.OnRaid);
        static string? Id(string? id) => string.IsNullOrWhiteSpace(id) ? null : id;
        GoLiveChannelId = Id(u.GoLiveChannelId);
        if (Id(u.ScheduleChannelId) != ScheduleChannelId)
        {
            ScheduleMessageId = null; // a new channel gets its own schedule post
        }

        ScheduleChannelId = Id(u.ScheduleChannelId);
        ClipChannelId = Id(u.ClipChannelId);
        WelcomeChannelId = Id(u.WelcomeChannelId);
        LogChannelId = Id(u.LogChannelId);
        // Older clients do not send the session channel: leave it as it is then.
        if (u.SessionChannelId is not null)
        {
            SessionChannelId = Id(u.SessionChannelId);
        }

        Mention = mention;
        Template = template;
        WelcomeTemplate = welcome;
    }

    /// <summary>The channels chosen for each feature (B6 defaults on connect).</summary>
    public void SetChannels(string? goLive, string? schedule, string? clips, string? welcome, string? log)
    {
        GoLiveChannelId = goLive;
        ScheduleChannelId = schedule;
        ClipChannelId = clips;
        WelcomeChannelId = welcome;
        LogChannelId = log;
    }

    /// <summary>Fills only the channels that are not chosen yet (a refresh after the bot got access to more channels).</summary>
    public void FillChannels(string? goLive, string? schedule, string? clips, string? welcome, string? log, string? sessions = null)
    {
        SessionChannelId ??= sessions;
        GoLiveChannelId ??= goLive;
        ScheduleChannelId ??= schedule;
        ClipChannelId ??= clips;
        WelcomeChannelId ??= welcome;
        LogChannelId ??= log;
    }

    public void SetMention(string mention) => Mention = DiscordMention.Parse(mention).Value;

    public void SetScheduleMessage(string? messageId) => ScheduleMessageId = messageId;

    /// <summary>Drops ids of channels and roles that no longer exist on the server.</summary>
    public void Forget(IReadOnlyCollection<string> existingChannelIds, IReadOnlyCollection<string> existingRoleIds)
    {
        string? Keep(string? id) => id is not null && existingChannelIds.Contains(id) ? id : null;
        GoLiveChannelId = Keep(GoLiveChannelId);
        ScheduleChannelId = Keep(ScheduleChannelId);
        if (ScheduleChannelId is null)
        {
            ScheduleMessageId = null;
        }

        ClipChannelId = Keep(ClipChannelId);
        WelcomeChannelId = Keep(WelcomeChannelId);
        LogChannelId = Keep(LogChannelId);
        var mention = DiscordMention.Parse(Mention);
        if (mention.Kind == "role" && !existingRoleIds.Contains(mention.RoleId!))
        {
            Mention = DiscordMention.None;
        }
    }
}

/// <summary>TC Bot modules (prototype bot card). Birthday shout-outs have no data yet (D13); subscriber role sync only shows the badge (D7c).</summary>
public sealed class DiscordBotModules : IAuditable
{
    public static readonly Guid SeedId = Guid.Parse("019ad000-0000-7000-8000-000000000002");

    private DiscordBotModules()
    {
    }

    public Guid Id { get; private set; } = SeedId;

    public bool GoLiveAlerts { get; private set; } = true;

    public bool ClipFeed { get; private set; } = true;

    public bool WelcomeMessages { get; private set; } = true;

    public bool SubscriberRoleSync { get; private set; } = true;

    public bool BirthdayShoutouts { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static DiscordBotModules Default() => new();

    public void Set(bool? goLiveAlerts = null, bool? clipFeed = null, bool? welcomeMessages = null, bool? subscriberRoleSync = null, bool? birthdayShoutouts = null)
    {
        if (birthdayShoutouts == true)
        {
            throw new DomainValidationException("birthdayShoutouts", "Birthday shout-outs are coming later");
        }

        GoLiveAlerts = goLiveAlerts ?? GoLiveAlerts;
        ClipFeed = clipFeed ?? ClipFeed;
        WelcomeMessages = welcomeMessages ?? WelcomeMessages;
        SubscriberRoleSync = subscriberRoleSync ?? SubscriberRoleSync;
    }
}

public static class DiscordVerificationLevels
{
    public static readonly IReadOnlyDictionary<string, int> ByName = new Dictionary<string, int> { ["low"] = 1, ["medium"] = 2, ["high"] = 3 };
}

/// <summary>Moderation tools for the server (D11). Off until the team turns them on, so connecting changes nothing on Discord.</summary>
public sealed class DiscordModerationSettings : IAuditable
{
    public static readonly Guid SeedId = Guid.Parse("019ad000-0000-7000-8000-000000000003");

    private DiscordModerationSettings()
    {
    }

    public Guid Id { get; private set; } = SeedId;

    public bool AutomodFilter { get; private set; }

    public bool BlockUnknownLinks { get; private set; }

    public bool CapsFilter { get; private set; }

    public bool RaidProtection { get; private set; }

    public bool SlowModeGeneral { get; private set; }

    /// <summary>1 low, 2 medium, 3 high.</summary>
    public int VerificationLevel { get; private set; } = 2;

    /// <summary>AutoMod rules the hub created, by purpose ("filter", "links"), so a save updates instead of duplicating.</summary>
    public Dictionary<string, string> AutomodRuleIds { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static DiscordModerationSettings Default() => new();

    public void Update(bool automodFilter, bool blockUnknownLinks, bool capsFilter, bool raidProtection, bool slowModeGeneral, string verificationLevel)
    {
        if (!DiscordVerificationLevels.ByName.TryGetValue(verificationLevel, out var level))
        {
            throw new DomainValidationException("verificationLevel", "Choose Low, Medium or High");
        }

        (AutomodFilter, BlockUnknownLinks, CapsFilter, RaidProtection, SlowModeGeneral, VerificationLevel) =
            (automodFilter, blockUnknownLinks, capsFilter, raidProtection, slowModeGeneral, level);
    }

    public void SetRuleId(string purpose, string? ruleId)
    {
        var ids = new Dictionary<string, string>(AutomodRuleIds);
        if (ruleId is null)
        {
            ids.Remove(purpose);
        }
        else
        {
            ids[purpose] = ruleId;
        }

        AutomodRuleIds = ids;
    }
}
