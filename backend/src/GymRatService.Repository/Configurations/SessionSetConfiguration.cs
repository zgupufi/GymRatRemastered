using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class SessionSetConfiguration : IEntityTypeConfiguration<SessionSet>
{
    public void Configure(EntityTypeBuilder<SessionSet> builder)
    {
        builder.ToTable("SessionSets", table =>
        {
            table.HasCheckConstraint("CK_SessionSets_Reps", "\"Reps\" >= 1 AND \"Reps\" <= 1000");
            table.HasCheckConstraint("CK_SessionSets_WeightKg", "CAST(\"WeightKg\" AS numeric) >= 0 AND CAST(\"WeightKg\" AS numeric) <= 2000");
            table.HasCheckConstraint("CK_SessionSets_RepsInReserve", "\"RepsInReserve\" IS NULL OR (\"RepsInReserve\" >= 0 AND \"RepsInReserve\" <= 3)");
            table.HasCheckConstraint("CK_SessionSets_SetNumber", "\"SetNumber\" >= 1");
        });

        builder.HasKey(set => set.Id);

        builder.Property(set => set.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(set => set.SetNumber).IsRequired();

        builder.Property(set => set.Reps).IsRequired();

        builder.Property(set => set.WeightKg).HasPrecision(7, 2).IsRequired();

        builder.Property(set => set.RepsInReserve);

        builder.Property(set => set.TargetWeightKg).HasPrecision(7, 2);

        builder.Property(set => set.HitLimitEarly).HasDefaultValue(false).IsRequired();

        builder.HasOne(set => set.Session).WithMany(session => session.Sets).HasForeignKey(set => set.SessionId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(set => set.Exercise).WithMany().HasForeignKey(set => set.ExerciseId).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(set => new { set.SessionId, set.ExerciseId, set.SetNumber })
            .IsUnique()
            .HasDatabaseName("UX_SessionSets_SessionId_ExerciseId_SetNumber");

        builder.HasIndex(set => set.ExerciseId);
    }
}
