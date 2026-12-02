using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class DeloadConfiguration : IEntityTypeConfiguration<Deload>
{
    public void Configure(EntityTypeBuilder<Deload> builder)
    {
        builder.ToTable("Deloads", table =>
        {
            table.HasCheckConstraint("CK_Deloads_Status", "\"Status\" >= 0 AND \"Status\" <= 4");
            table.HasCheckConstraint("CK_Deloads_Trigger", "\"Trigger\" >= 0 AND \"Trigger\" <= 1");
            table.HasCheckConstraint("CK_Deloads_Window",
                "(\"StartsAt\" IS NULL AND \"EndsAt\" IS NULL) OR (\"StartsAt\" IS NOT NULL AND \"EndsAt\" IS NOT NULL AND \"EndsAt\" >= \"StartsAt\")");
        });

        builder.HasKey(deload => deload.Id);

        builder.Property(deload => deload.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(deload => deload.Status).IsRequired();

        builder.Property(deload => deload.Trigger).IsRequired();

        builder.Property(deload => deload.CreatedAt).IsRequired();

        builder.Property(deload => deload.AvailableFrom).IsRequired();

        builder.HasOne<User>().WithMany().HasForeignKey(deload => deload.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(deload => deload.Exercise).WithMany().HasForeignKey(deload => deload.ExerciseId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(deload => new { deload.UserId, deload.ExerciseId }, "IX_Deloads_UserId_ExerciseId");

        builder.HasIndex(deload => new { deload.UserId, deload.ExerciseId }, "UX_Deloads_UserId_ExerciseId_Pending")
            .IsUnique()
            .HasFilter("\"Status\" = 0 AND \"StartsAt\" IS NULL");
    }
}
