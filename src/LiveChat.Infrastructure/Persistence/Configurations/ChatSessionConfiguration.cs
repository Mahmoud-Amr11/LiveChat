using LiveChat.Domain.Entities;
using LiveChat.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LiveChat.Infrastructure.Persistence.Configurations
{
    public class ChatSessionConfiguration
        : IEntityTypeConfiguration<ChatSession>
    {
        public void Configure(EntityTypeBuilder<ChatSession> builder)
        {
            builder.ToTable("ChatSessions", table =>
            {
                table.HasCheckConstraint(
                    "CK_ChatSessions_ExpiresAt",
                    "[ExpiresAt] > [CreatedAt]");

                table.HasCheckConstraint(
                    "CK_ChatSessions_Status",
                    "[Status] IN (1, 2, 3, 4)");
            });

            builder.HasKey(x => x.Id);
            builder.Property(x => x.Id)
                .ValueGeneratedNever();

            builder.Property(x => x.UserId)
                .IsRequired();

            builder.Property(x => x.AssignedAdminId)
                .IsRequired(false);



            builder.Property(x => x.Status)
                .HasConversion<int>()
                .IsRequired()
                .HasDefaultValue(
                    LiveChat.Domain.Enums.ChatStatus.WaitingForAdmin);


            builder.Property(x => x.CloseReason)
                .HasConversion<int>()
                .IsRequired(false);

            builder.Property(x => x.CreatedAt)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.LastActivityAt)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.ExpiresAt)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.ClosedAt)
                .HasColumnType("datetime2");

            builder.Property(x => x.LastAdminMessageAt)
                .HasColumnType("datetime2");

            builder.Property(x => x.LastUserMessageAt)
                .HasColumnType("datetime2");


            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);


            builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(x => x.AssignedAdminId)
            .OnDelete(DeleteBehavior.Restrict);

            builder.HasMany(x => x.Messages)
                .WithOne(x => x.ChatSession)
                .HasForeignKey(x => x.ChatSessionId)
                .OnDelete(DeleteBehavior.Cascade);


            builder.HasIndex(x => new { x.UserId, x.Status });

            builder.HasIndex(x => new { x.AssignedAdminId, x.Status });

            builder.HasIndex(x => new
            {
                x.Status,
                x.ExpiresAt
            });

            builder.HasIndex(x => new
            {
                x.Status,
                x.LastAdminMessageAt
            });
            builder.HasIndex(x => x.UserId)
    .IsUnique()
    .HasFilter("[Status] IN (1, 2)");
        }
    }
}

