using LiveChat.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LiveChat.Infrastructure.Persistence.Configurations
{
    public class ChatAttachmentConfiguration
        : IEntityTypeConfiguration<ChatAttachment>
    {
        public void Configure(EntityTypeBuilder<ChatAttachment> builder)
        {
            builder.ToTable("ChatAttachments", table =>
            {
                table.HasCheckConstraint(
                    "CK_ChatAttachments_Size",
                    "[SizeInBytes] > 0");

                table.HasCheckConstraint(
                    "CK_ChatAttachments_Type",
                    "[AttachmentType] IN (1, 2, 3)");

                table.HasCheckConstraint(
                    "CK_ChatAttachments_Duration",
                    "([AttachmentType] = 3 AND [DurationSeconds] > 0) OR " +
                    "([AttachmentType] IN (1, 2) AND [DurationSeconds] IS NULL)");
            });

            builder.HasKey(x => x.Id);

            builder.Property(x => x.AttachmentType)
                .HasConversion<int>()
                .IsRequired();

            builder.Property(x => x.OriginalFileName)
                .HasMaxLength(255)
                .IsRequired();

            builder.Property(x => x.ContentType)
                .HasMaxLength(150)
                .IsRequired();

            builder.Property(x => x.StorageKey)
                .HasMaxLength(512)
                .IsRequired();

            builder.Property(x => x.SizeInBytes)
                .IsRequired();

            builder.Property(x => x.UploadedAt)
                .HasColumnType("datetime2")
                .IsRequired();

            builder.Property(x => x.DurationSeconds)
                .IsRequired(false);


            builder.HasOne(x => x.ChatMessage)
                .WithMany(x => x.Attachments)
                .HasForeignKey(x => x.ChatMessageId)
                .OnDelete(DeleteBehavior.Cascade);


            builder.HasIndex(x => x.ChatMessageId);

            builder.HasIndex(x => x.StorageKey)
                .IsUnique();
        }
    }
}
