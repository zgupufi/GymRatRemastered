namespace GymRatService.Common.Errors;

public static class ErrorCodes
{
    public const string ExerciseNotFound = "BLException_ExercisesService_ExerciseNotFound";

    public const string DuplicateCustomExerciseName = "BLException_ExercisesService_DuplicateCustomExerciseName";

    public const string ArchivedCustomExerciseName = "BLException_ExercisesService_ArchivedCustomExerciseName";

    public const string CustomExerciseLimitReached = "BLException_ExercisesService_CustomExerciseLimitReached";

    public const string EmailAlreadyExists = "BLException_AuthService_EmailAlreadyExists";

    public const string InvalidCredentials = "BLException_AuthService_InvalidCredentials";

    public const string InvalidRefreshToken = "BLException_AuthService_InvalidRefreshToken";

    public const string InvalidResetToken = "BLException_AuthService_InvalidResetToken";

    public const string OriginNotAllowed = "BLException_AuthService_OriginNotAllowed";

    public const string TooManyAttempts = "BLException_AuthService_TooManyAttempts";

    public const string UnauthorizedAccess = "BLException_AuthService_UnauthorizedAccess";

    public const string UserNotFound = "BLException_UsersService_UserNotFound";

    public const string InvalidPassword = "BLException_UsersService_InvalidPassword";

    public const string WorkoutNotFound = "BLException_WorkoutsService_WorkoutNotFound";

    public const string WorkoutChanged = "BLException_WorkoutsService_WorkoutChanged";

    public const string TooManyWorkouts = "BLException_WorkoutsService_TooManyWorkouts";

    public const string WorkoutExerciseNotFound = "BLException_WorkoutsService_ExerciseNotFound";

    public const string SessionNotFound = "BLException_SessionsService_SessionNotFound";

    public const string SessionAlreadyFinished = "BLException_SessionsService_SessionAlreadyFinished";

    public const string SetsChanged = "BLException_SessionsService_SetsChanged";

    public const string RecoveredSessionOutOfRange = "BLException_SessionsService_RecoveredSessionOutOfRange";

    public const string LastSetOfSession = "BLException_SessionsService_LastSetOfSession";

    public const string SessionNotFinished = "BLException_SessionRatingsService_SessionNotFinished";

    public const string SessionRatingWindowClosed = "BLException_SessionRatingsService_RatingWindowClosed";

    public const string SessionExerciseNotFound = "BLException_SessionRatingsService_ExerciseNotInSession";

    public const string DeloadNotFound = "BLException_DeloadsService_DeloadNotFound";

    public const string DeloadNotActive = "BLException_DeloadsService_DeloadNotActive";

    public const string DeloadNotOffered = "BLException_DeloadsService_DeloadNotOffered";

    public const string ChatRateLimited = "BLException_ChatService_RateLimited";

    public const string ChatTokenBudgetExceeded = "BLException_ChatService_TokenBudgetExceeded";

    public const string ChatProviderUnavailable = "BLException_ChatService_ProviderUnavailable";

    public const string ChatProviderBusy = "BLException_ChatService_ProviderBusy";

    public const string ChatAppLimitReached = "BLException_ChatService_AppLimitReached";

    public const string ChatInvalidReply = "BLException_ChatService_InvalidReply";

    public const string CoachSuggestionNotFound = "BLException_CoachService_SuggestionNotFound";

    public const string CoachSuggestionNotPending = "BLException_CoachService_SuggestionNotPending";

    public const string CoachSuggestionExerciseNotInWorkout = "BLException_CoachService_ExerciseNotInWorkout";

    public const string CoachSuggestionStale = "BLException_CoachService_SuggestionStale";

    public const string CoachSuggestionInvalidChange = "BLException_CoachService_InvalidChange";

    public const string CoachSuggestionOutdated = "BLException_CoachService_SuggestionOutdated";

    public const string CoachNoDetectedPattern = "BLException_CoachService_NoDetectedPattern";

    public const string CoachChangeNotSupported = "BLException_CoachService_ChangeNotSupportedByPattern";

    public const string CoachUserRequestRequired = "BLException_CoachService_UserRequestRequired";

    public const string CoachInvalidVariant = "BLException_CoachService_InvalidVariant";

    public const string CoachTooManyProposals = "BLException_CoachService_TooManyProposals";

    public const string CoachTooManyWorkoutEdits = "BLException_CoachService_TooManyWorkoutEdits";

    public const string CoachWorkoutAlreadySaved = "BLException_CoachService_WorkoutAlreadySaved";

    public const string InvalidRequest = "BLException_Validation_InvalidRequest";

    public const string InternalServerError = "InternalServerError";
}
