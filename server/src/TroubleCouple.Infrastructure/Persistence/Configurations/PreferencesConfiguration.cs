using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Users;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class UserPreferencesConfiguration : IEntityTypeConfiguration<UserPreferences>
{
    public void Configure(EntityTypeBuilder<UserPreferences> builder)
    {
        builder.ToTable("user_preferences", t =>
        {
            t.HasCheckConstraint("ck_user_preferences_theme", In("theme", UserPreferences.Themes));
            t.HasCheckConstraint("ck_user_preferences_accent", In("accent", UserPreferences.Accents));
            t.HasCheckConstraint("ck_user_preferences_density", In("density", UserPreferences.Densities));
        });
        builder.HasKey(p => p.UserId);
        builder.HasOne<User>().WithOne().HasForeignKey<UserPreferences>(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(p => p.Theme).HasMaxLength(16);
        builder.Property(p => p.Accent).HasMaxLength(16);
        builder.Property(p => p.Density).HasMaxLength(16);
    }

    internal static string In(string column, IEnumerable<string> values) => $"{column} IN ({string.Join(", ", values.Select(v => $"'{v}'"))})";
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("notification_preferences", t =>
        {
            t.HasCheckConstraint("ck_notification_preferences_event_type", UserPreferencesConfiguration.In("event_type", NotificationEvents.All));
            t.HasCheckConstraint("ck_notification_preferences_channel", UserPreferencesConfiguration.In("channel", NotificationChannels.All));
        });
        builder.HasKey(p => new { p.UserId, p.EventType, p.Channel });
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(p => p.EventType).HasMaxLength(32);
        builder.Property(p => p.Channel).HasMaxLength(16);
    }
}
