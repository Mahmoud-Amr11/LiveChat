using LiveChat.Domain.Entities;
using LiveChat.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LiveChat.Infrastructure.Persistence.Configurations
{

    public class ChatMessageConfiguration
        : IEntityTypeConfiguration<ChatMessage>
    {
        public void Configure(EntityTypeBuilder<ChatMessage> builder)
        {
            builder.ToTable("ChatMessages", table =>
            {
                table.HasCheckConstraint(
                    "CK_ChatMessages_SenderType",
                    "[SenderType] IN (1, 2, 3)");

                table.HasCheckConstraint(
                    "CK_ChatMessages_MessageType",
                    "[MessageType] IN (1, 2, 3)");

                table.HasCheckConstraint(
                    "CK_ChatMessages_MessageContent",
                    "([MessageType] = 1 AND [Content] IS NOT NULL " +
                    "AND LEN(LTRIM(RTRIM([Content]))) > 0) OR " +
                    "([MessageType] = 2) OR " +
                    "([MessageType] = 3 AND [Content] IS NOT NULL " +
                    "AND LEN(LTRIM(RTRIM([Content]))) > 0)");
                table.HasCheckConstraint(
                    "CK_ChatMessages_Sender",
                    "(([SenderType] = 3 AND [SenderUserId] IS NULL " +
                    "AND [MessageType] = 3) OR " +
                    "([SenderType] IN (1, 2) AND [SenderUserId] IS NOT NULL " +
                    "AND [MessageType] IN (1, 2)))");
            });

            builder.HasKey(x => x.Id);

            builder.Property(x => x.Id)
                .ValueGeneratedNever();

            builder.Property(x => x.SenderType)
                .HasConversion<int>()
                .IsRequired();

            builder.Property(x => x.MessageType)
                .HasConversion<int>()
                .IsRequired();
            builder.Property(x => x.Content)
                .HasMaxLength(4000);
            builder.Property(x => x.SentAt)
                .HasColumnType("datetime2")
                .IsRequired();
            builder.Property(x => x.SeenAt)
                .HasColumnType("datetime2");


            builder.HasOne(x => x.ChatSession)
                .WithMany(x => x.Messages)
                .HasForeignKey(x => x.ChatSessionId)
                .OnDelete(DeleteBehavior.Cascade);


            builder.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.SenderUserId)
                .OnDelete(DeleteBehavior.SetNull);


            builder.HasMany(x => x.Attachments)
                .WithOne(x => x.ChatMessage)
                .HasForeignKey(x => x.ChatMessageId)
                .OnDelete(DeleteBehavior.Cascade);


            builder.HasIndex(x => new
            {
                x.ChatSessionId,
                x.SentAt
            });

            builder.HasIndex(x => new
            {
                x.ChatSessionId,
                x.SeenAt
            });
        }
    }
}
