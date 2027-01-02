using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class WorkoutExerciseConfiguration : IEntityTypeConfiguration<WorkoutExercise>
{
    public void Configure(EntityTypeBuilder<WorkoutExercise> builder)
    {
        builder.ToTable("WorkoutExercises", table =>
        {
            table.HasCheckConstraint("CK_WorkoutExercises_TargetSets", "\"TargetSets\" >= 1 AND \"TargetSets\" <= 20");
        });

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(entry => entry.Position).IsRequired();

        builder.Property(entry => entry.TargetSets).IsRequired();

        builder.Property(entry => entry.RepsMin).IsRequired();

        builder.Property(entry => entry.RepsMax).IsRequired();

        builder.Property(entry => entry.RirMin).IsRequired();

        builder.Property(entry => entry.RirMax).IsRequired();

        builder.Property(entry => entry.WeightStepKg).HasPrecision(5, 2).IsRequired();

        builder.Property(entry => entry.WeightStepChosenAt);

        builder.HasOne<Workout>().WithMany(workout => workout.Exercises).HasForeignKey(entry => entry.WorkoutId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(entry => entry.Exercise).WithMany().HasForeignKey(entry => entry.ExerciseId).OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(entry => new { entry.WorkoutId, entry.Position })
            .IsUnique()
            .HasDatabaseName("UX_WorkoutExercises_WorkoutId_Position");

        builder.HasIndex(entry => entry.ExerciseId);
    }
}
