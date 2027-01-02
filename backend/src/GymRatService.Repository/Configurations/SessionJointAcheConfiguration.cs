using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GymRatService.Repository.Configurations;

public class SessionJointAcheConfiguration : IEntityTypeConfiguration<SessionJointAche>
{
    public void Configure(EntityTypeBuilder<SessionJointAche> builder)
    {
        builder.ToTable("SessionJointAches");

        builder.HasKey(ache => ache.Id);

        builder.Property(ache => ache.Id).ValueGeneratedOnAdd().HasDefaultValueSql("uuid_generate_v7()");

        builder.Property(ache => ache.RecordedAt).IsRequired();

        builder.HasOne<User>().WithMany().HasForeignKey(ache => ache.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<WorkoutSession>().WithMany().HasForeignKey(ache => ache.SessionId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<ExerciseCard>().WithMany().HasForeignKey(ache => ache.ExerciseId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(ache => new { ache.SessionId, ache.ExerciseId }, "UX_SessionJointAches_SessionId_ExerciseId").IsUnique();

        builder.HasIndex(ache => new { ache.UserId, ache.ExerciseId }, "IX_SessionJointAches_UserId_ExerciseId");

        builder.HasIndex(ache => ache.ExerciseId);
    }
}
