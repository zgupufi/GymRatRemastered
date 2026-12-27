using GymRatService.Common.Enums;
using GymRatService.Repository.Search;

namespace GymRatService.BLL.Tests.Search;

public sealed class ExerciseSearchMatcherTests
{
    private static ExerciseSearchCandidate Candidate(
        string name,
        string? terms = null,
        Equipment equipment = Equipment.Barbell,
        MuscleGroup main = MuscleGroup.Chest,
        params Muscle[] secondary) =>
        new(Guid.NewGuid(), [name], name, terms is null ? [] : [terms], equipment, main, secondary);

    private static ExerciseSearchRank? Rank(string typed, ExerciseSearchCandidate candidate) =>
        ExerciseSearchMatcher.Match(ExerciseSearchMatcher.Parse(typed), candidate);

    [Theory]
    [InlineData("pull up")]
    [InlineData("pullup")]
    [InlineData("pullups")]
    [InlineData("pull ups")]
    [InlineData("Pull-Up")]
    [InlineData("PULL UP")]
    public void Match_FindsPullUpsInEverySpelling(string typed)
    {
        Assert.Equal(ExerciseSearchRank.ExactName, Rank(typed, Candidate("Pull-ups")));
    }

    [Theory]
    [InlineData("pull down", "Lat Pulldown (Wide Grip)")]
    [InlineData("lat pull down", "Lat Pulldown (Wide Grip)")]
    [InlineData("skull crusher", "Dumbbell Skullcrushers")]
    [InlineData("kick back", "Triceps Kickbacks")]
    [InlineData("cross over", "Cable Crossovers")]
    [InlineData("wood chopper", "Cable Woodchoppers")]
    [InlineData("dead lift", "Deadlift")]
    [InlineData("facepull", "Face Pulls")]
    [InlineData("chinups", "Chin-ups")]
    [InlineData("situp", "Decline Sit-ups")]
    [InlineData("stepup", "Step-ups")]
    public void Match_JoinsAndSplitsWords(string typed, string name)
    {
        Assert.NotNull(Rank(typed, Candidate(name)));
    }

    [Theory]
    [InlineData("db press", "Flat Dumbbell Press")]
    [InlineData("dumbell press", "Flat Dumbbell Press")]
    [InlineData("bb row", "Barbell Rows")]
    [InlineData("flys", "Flat Dumbbell Flyes")]
    [InlineData("tris", "Triceps Pushdowns")]
    public void Match_ReplacesShortForms(string typed, string name)
    {
        Assert.NotNull(Rank(typed, Candidate(name, equipment: Equipment.Dumbbells)));
    }

    [Fact]
    public void Match_ReplacesAbsWithCoreAndBwWithBodyweight()
    {
        Assert.Equal(ExerciseSearchRank.MainMuscleOrEquipment, Rank("abs", Candidate("Plank", main: MuscleGroup.Core)));
        Assert.Equal(ExerciseSearchRank.MainMuscleOrEquipment, Rank("bw", Candidate("Plank", equipment: Equipment.Bodyweight)));
    }

    [Fact]
    public void Match_DropsFinalSButNotFromSsOrLats()
    {
        Assert.NotNull(Rank("squats", Candidate("Squat")));
        Assert.NotNull(Rank("press", Candidate("Bench Press")));
        Assert.Null(Rank("lats", Candidate("Lateral Raises")));
        Assert.NotNull(Rank("lats", Candidate("Pull-ups", secondary: Muscle.Lats)));
    }

    [Fact]
    public void Match_RequiresTheStartOfAWord()
    {
        Assert.Null(Rank("chin", Candidate("Chest Press Machine")));
        Assert.Null(Rank("back", Candidate("Triceps Kickbacks")));
        Assert.NotNull(Rank("back", Candidate("Back Extensions")));
    }

    [Fact]
    public void Match_LetsShortWordsMatchOnlyTheName()
    {
        Assert.NotNull(Rank("ez curl", Candidate("EZ Bar Curls")));
        Assert.Null(Rank("ab", Candidate("Plank", main: MuscleGroup.Core, terms: "ab hold")));
        Assert.NotNull(Rank("bar", Candidate("Plank", terms: "bar hold")));
    }

    [Fact]
    public void Match_SplitsMuscleNamesIntoWords()
    {
        var bench = Candidate("Bench Press", secondary: Muscle.FrontDeltoids);

        Assert.Equal(ExerciseSearchRank.SecondaryMuscle, Rank("front delt", bench));
        Assert.Null(Rank("deltoids front rear", bench));
    }

    [Fact]
    public void Match_RanksNameBeforeMainMuscleBeforeSecondaryMuscle()
    {
        Assert.Equal(ExerciseSearchRank.NameOrSearchTerms, Rank("triceps", Candidate("Triceps Kickbacks", main: MuscleGroup.Triceps)));
        Assert.Equal(ExerciseSearchRank.MainMuscleOrEquipment, Rank("triceps", Candidate("Close-Grip Bench Press", main: MuscleGroup.Triceps)));
        Assert.Equal(ExerciseSearchRank.SecondaryMuscle, Rank("triceps", Candidate("Bench Press", secondary: Muscle.Triceps)));
        Assert.Equal(ExerciseSearchRank.NameOrSearchTerms, Rank("military press", Candidate("Overhead Press", terms: "military press ohp")));
    }

    [Fact]
    public void Match_PutsAnEqualNameFirstWithOrWithoutAPlural()
    {
        Assert.Equal(ExerciseSearchRank.ExactName, Rank("crunch", Candidate("Crunches")));
        Assert.Equal(ExerciseSearchRank.ExactName, Rank("bench press", Candidate("Bench Press")));
        Assert.Equal(ExerciseSearchRank.NameOrSearchTerms, Rank("bench press", Candidate("Incline Bench Press")));
    }

    [Fact]
    public void Match_ReturnsNothingForAWordThatIsNowhere()
    {
        Assert.Null(Rank("kettlebell swing", Candidate("Squats")));
    }

    [Fact]
    public void Parse_IsEmptyForBlankOrPunctuationOnlyText()
    {
        Assert.True(ExerciseSearchMatcher.Parse(null).IsEmpty);
        Assert.True(ExerciseSearchMatcher.Parse("  ").IsEmpty);
        Assert.True(ExerciseSearchMatcher.Parse(" - / ( ) ").IsEmpty);
        Assert.Null(ExerciseSearchMatcher.Match(ExerciseSearchMatcher.Parse(null), Candidate("Squats")));
    }

    [Fact]
    public void Match_IgnoresAccents()
    {
        Assert.NotNull(Rank("impins", Candidate("Împins la piept")));
    }

    [Theory]
    [InlineData("bench presses", "Bench Press")]
    [InlineData("squatting", "Squats")]
    [InlineData("pressing", "Bench Press")]
    [InlineData("curling", "Hammer Curls")]
    [InlineData("flye", "Flat Dumbbell Flyes")]
    [InlineData("squats!", "Squats")]
    [InlineData("(pull up)", "Pull-ups")]
    [InlineData("bench press?!", "Bench Press")]
    public void Match_UnderstandsMorePluralsEndingsAndTrailingPunctuation(string typed, string name)
    {
        Assert.NotNull(Rank(typed, Candidate(name)));
    }

    [Fact]
    public void Parse_KeepsTheTextFlagForPunctuationOnlyInput()
    {
        Assert.True(ExerciseSearchMatcher.Parse("(((").HasText);
        Assert.True(ExerciseSearchMatcher.Parse("(((").IsEmpty);
        Assert.False(ExerciseSearchMatcher.Parse("   ").HasText);
    }
}
