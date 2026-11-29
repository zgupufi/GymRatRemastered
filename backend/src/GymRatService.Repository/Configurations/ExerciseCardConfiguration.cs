using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class ExerciseCardConfiguration : IEntityTypeConfiguration<ExerciseCard>
{
    public void Configure(EntityTypeBuilder<ExerciseCard> builder)
    {
        builder.ToTable("ExerciseCards", table => table.HasCheckConstraint("CK_Exercises_Ownership",
            """("OwnerId" IS NULL AND "NormalizedName" IS NULL AND "Note" IS NULL AND "ArchivedAt" IS NULL AND "Difficulty" IS NOT NULL AND "MovementPattern" IS NOT NULL) OR ("OwnerId" IS NOT NULL AND "NormalizedName" IS NOT NULL)"""));

        builder.HasKey(exercise => exercise.Id);

        builder.Property(exercise => exercise.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(exercise => exercise.Name).HasMaxLength(100).IsRequired();

        builder.Property(exercise => exercise.MainMuscle).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.Property(exercise => exercise.Equipment).HasConversion<string>().HasMaxLength(50).IsRequired();

        builder.Property(exercise => exercise.Difficulty).HasConversion<string>().HasMaxLength(20);

        builder.Property(exercise => exercise.MovementPattern).HasConversion<string>().HasMaxLength(20);

        builder.Property(exercise => exercise.YoutubeLink).HasMaxLength(200);

        builder.Property(exercise => exercise.NormalizedName).HasMaxLength(400);
        builder.Property(exercise => exercise.Note).HasMaxLength(2000);

        builder.Property(exercise => exercise.ArchivedAt).IsConcurrencyToken();
        builder.HasOne<User>().WithMany().HasForeignKey(exercise => exercise.OwnerId)
            .HasConstraintName("FK_Exercises_Users_OwnerId").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(exercise => exercise.OwnerId).HasDatabaseName("IX_Exercises_OwnerId");
        builder.HasIndex(exercise => exercise.Name).HasDatabaseName("IX_Exercises_Name").IsUnique().HasFilter("\"OwnerId\" IS NULL");
        builder.HasIndex(exercise => new { exercise.OwnerId, exercise.NormalizedName })
            .HasDatabaseName("IX_Exercises_OwnerId_NormalizedName").IsUnique().HasFilter("\"OwnerId\" IS NOT NULL");

        builder.HasMany(exercise => exercise.SecondaryMuscles)
            .WithOne()
            .HasForeignKey(secondary => secondary.ExerciseId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(exercise => exercise.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.ExerciseId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
