namespace GymRatService.Common.Constants;

public static class AssistedExercises
{
    private static readonly HashSet<Guid> Ids =
    [
        Guid.Parse("01a17eb2-f807-7e3c-a4ac-1c1dacfa3216"),
        Guid.Parse("01a17eb2-f837-750f-a94b-6ecfb2d41104"),
    ];

    public static bool Contains(Guid exerciseId) => Ids.Contains(exerciseId);
}
