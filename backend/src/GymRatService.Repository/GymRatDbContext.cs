using GymRatService.Repository.Entities;
using Microsoft.EntityFrameworkCore;

namespace GymRatService.Repository;

public class GymRatDbContext(DbContextOptions<GymRatDbContext> options) : DbContext(options)
{
    public DbSet<ExerciseCard> Exercises => Set<ExerciseCard>();

    public DbSet<User> Users => Set<User>();

    public DbSet<SplitDay> SplitDays => Set<SplitDay>();

    public DbSet<Workout> Workouts => Set<Workout>();

    public DbSet<WorkoutExercise> WorkoutExercises => Set<WorkoutExercise>();

    public DbSet<WorkoutSession> WorkoutSessions => Set<WorkoutSession>();

    public DbSet<SessionSet> SessionSets => Set<SessionSet>();

    public DbSet<CoachSuggestion> CoachSuggestions => Set<CoachSuggestion>();

    public DbSet<Deload> Deloads => Set<Deload>();

    public DbSet<SessionJointAche> SessionJointAches => Set<SessionJointAche>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<CoachUsage> CoachUsages => Set<CoachUsage>();

    public DbSet<CoachAppUsage> CoachAppUsages => Set<CoachAppUsage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GymRatDbContext).Assembly);
    }
}
