using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TicketTracker.Api.Domain;

namespace TicketTracker.Api.Data;

public sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        var statusConverter = new ValueConverter<TicketStatus, string>(
            v => v.ToSnakeCaseString(),
            v => ParseStatusOrThrow(v));

        var priorityConverter = new ValueConverter<TicketPriority, string>(
            v => v.ToSnakeCaseString(),
            v => ParsePriorityOrThrow(v));

        builder.ToTable("Tickets", table =>
        {
            table.HasCheckConstraint(
                "CK_Tickets_Status",
                "[Status] IN ('open', 'in_progress', 'closed')");
            table.HasCheckConstraint(
                "CK_Tickets_Priority",
                "[Priority] IN ('low', 'medium', 'high')");
        });

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Title)
            .IsRequired()
            .HasMaxLength(Ticket.TitleMaxLength);

        builder.Property(t => t.Description)
            .HasMaxLength(Ticket.DescriptionMaxLength);

        builder.Property(t => t.Status)
            .IsRequired()
            .HasMaxLength(20)
            .HasConversion(statusConverter);

        builder.Property(t => t.Priority)
            .IsRequired()
            .HasMaxLength(20)
            .HasConversion(priorityConverter);

        builder.Property(t => t.AssignedToUserId)
            .HasMaxLength(450);

        builder.HasOne(t => t.AssignedToUser)
            .WithMany()
            .HasForeignKey(t => t.AssignedToUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property(t => t.CreatedByUserId)
            .HasMaxLength(450);

        builder.Property(t => t.UpdatedByUserId)
            .HasMaxLength(450);

        builder.Property(t => t.CreatedAt)
            .IsRequired()
            .HasConversion(EfValueConverters.UtcDateTime);

        builder.Property(t => t.UpdatedAt)
            .IsRequired()
            .HasConversion(EfValueConverters.UtcDateTime);

        // Supports filtered + ordered ticket listing and DB-side summary aggregations
        builder.HasIndex(t => new { t.Status, t.CreatedAt })
            .HasDatabaseName("IX_Tickets_Status_CreatedAt");

        builder.HasIndex(t => t.Priority)
            .HasDatabaseName("IX_Tickets_Priority");

        builder.HasIndex(t => t.CreatedAt)
            .HasDatabaseName("IX_Tickets_CreatedAt");

        builder.HasIndex(t => t.AssignedToUserId)
            .HasDatabaseName("IX_Tickets_AssignedToUserId");
    }

    private static TicketStatus ParseStatusOrThrow(string value) =>
        TicketEnumExtensions.TryParseStatus(value, out var status)
            ? status
            : throw new InvalidOperationException($"Unknown TicketStatus value in database: '{value}'.");

    private static TicketPriority ParsePriorityOrThrow(string value) =>
        TicketEnumExtensions.TryParsePriority(value, out var priority)
            ? priority
            : throw new InvalidOperationException($"Unknown TicketPriority value in database: '{value}'.");
}
