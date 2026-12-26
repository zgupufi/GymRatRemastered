namespace GymRatService.Repository.Search;

public enum ExerciseSearchRank
{
    ExactName = 0,
    NameOrSearchTerms = 1,
    MainMuscleOrEquipment = 2,
    SecondaryMuscle = 3,
}
