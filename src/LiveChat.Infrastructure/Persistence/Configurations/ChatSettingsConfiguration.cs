using LiveChat.Domain.Entities;
using LiveChat.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LiveChat.Infrastructure.Persistence.Configurations
{
    public class ChatSettingsConfiguration
      : IEntityTypeConfiguration<ChatSettings>
    {
        public void Configure(EntityTypeBuilder<ChatSettings> builder)
        {
            builder.ToTable("ChatSettings", table =>
            {
                table.HasCheckConstraint(
                    "CK_ChatSettings_Id",
                    "[Id] = 1");

                table.HasCheckConstraint(
                    "CK_ChatSettings_MaxMessageLength",
                    "[MaxUserMessageLength] BETWEEN 1 AND 4000");

                table.HasCheckConstraint(
                    "CK_ChatSettings_MaxDuration",
                    "[MaxUserChatDurationMinutes] > 0");
            });

            builder.HasKey(x => x.Id);

            builder.Property(x => x.Id)
                .ValueGeneratedNever();

            builder.Property(x => x.MaxUserMessageLength)
                .IsRequired();

            builder.Property(x => x.MaxUserChatDurationMinutes)
                .IsRequired();

            builder.Property(x => x.UpdatedAt)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.UpdatedByAdminId)
                .IsRequired(false);

            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.UpdatedByAdminId)
                .OnDelete(DeleteBehavior.SetNull);


            builder.HasData(new ChatSettings
            {
                Id = 1,
                MaxUserMessageLength = 1000,
                MaxUserChatDurationMinutes = 30,
                UpdatedAt = new DateTime(
                    2026, 12, 29, 0, 0, 0, DateTimeKind.Utc),
                UpdatedByAdminId = null
            });
        }
    }
}

