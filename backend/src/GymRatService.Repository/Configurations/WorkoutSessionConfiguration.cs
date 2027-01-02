using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class WorkoutSessionConfiguration : IEntityTypeConfiguration<WorkoutSession>
{
    public void Configure(EntityTypeBuilder<WorkoutSession> builder)
    {
        builder.Property(session => session.WorkoutName).HasMaxLength(100);

        builder.ToTable("WorkoutSessions", table =>
        {
            table.HasCheckConstraint("CK_WorkoutSessions_Readiness",
                "\"Readiness\" IS NULL OR (\"Readiness\" >= 1 AND \"Readiness\" <= 5)");
            table.HasCheckConstraint("CK_WorkoutSessions_SessionRpe",
                "\"SessionRpe\" IS NULL OR (\"SessionRpe\" >= 0 AND \"SessionRpe\" <= 10)");
            table.HasCheckConstraint("CK_WorkoutSessions_DurationOverrideSeconds",
                "\"DurationOverrideSeconds\" IS NULL OR \"DurationOverrideSeconds\" > 0");
        });

        builder.HasKey(session => session.Id);

        builder.Property(session => session.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(session => session.StartedAt).IsRequired();

        builder.HasOne<User>().WithMany().HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Workout>().WithMany().HasForeignKey(session => session.WorkoutId).OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(session => new { session.UserId, session.WorkoutId });

        builder.HasIndex(session => session.WorkoutId);

        builder.HasIndex(session => new { session.UserId, session.FinishedAt });

        builder.HasIndex(session => session.UserId)
            .IsUnique()
            .HasDatabaseName("UX_WorkoutSessions_UserId_Open")
            .HasFilter("\"FinishedAt\" IS NULL");
    }
}
