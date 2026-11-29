using Shouldly;
using TroubleCouple.Domain.Common;
using TroubleCouple.Domain.Discord;

namespace TroubleCouple.Domain.Tests.Discord;

public sealed class DiscordTemplateTests
{
    [Fact]
    public void Default_template_is_valid_and_renders_the_prototype_preview()
    {
        DiscordTemplate.Validate(DiscordTemplate.DefaultGoLive, DiscordTemplate.Variables).ShouldBeEmpty();

        var text = DiscordTemplate.Render(DiscordTemplate.DefaultGoLive, new Dictionary<string, string>
        {
            ["streamer"] = "TroubleCouple",
            ["title"] = "It Takes Two finale",
            ["game"] = "It Takes Two",
            ["role"] = "@Stream Pings",
        });

        text.ShouldBe("Hey @Stream Pings! TroubleCouple is live: **It Takes Two finale** (It Takes Two). Come hang out 💜");
    }

    [Fact]
    public void Unknown_variables_are_named()
    {
        DiscordTemplate.Validate("Live with {viewers} people", DiscordTemplate.Variables)
            .ShouldBe(["Unknown variable {viewers}. Use {streamer}, {title}, {game}, {role} or {link}."]);
    }

    [Fact]
    public void Empty_and_too_long_templates_are_refused()
    {
        DiscordTemplate.Validate("   ", DiscordTemplate.Variables).ShouldBe(["Write a message first"]);
        DiscordTemplate.Validate(new string('a', 2001), DiscordTemplate.Variables).ShouldBe(["Keep it under 2,000 characters"]);
    }

    [Fact]
    public void Mentions_parse_and_limit_who_is_pinged()
    {
        var role = DiscordMention.Parse("role:123");
        role.Text.ShouldBe("<@&123>");
        role.AllowedParse.ShouldBeEmpty();
        role.AllowedRoles.ShouldBe(["123"]);

        var everyone = DiscordMention.Parse("everyone");
        everyone.Text.ShouldBe("@everyone");
        everyone.AllowedParse.ShouldBe(["everyone"]);

        var none = DiscordMention.Parse("none");
        none.Text.ShouldBe(string.Empty);
        none.AllowedParse.ShouldBeEmpty();
        none.AllowedRoles.ShouldBeEmpty();

        Should.Throw<DomainValidationException>(() => DiscordMention.Parse("role:abc")).Message.ShouldBe("Choose a role, @everyone or no mention");
    }
}
