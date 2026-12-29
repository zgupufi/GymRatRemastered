using System.Globalization;
using GymRatService.Common.Constants;
using GymRatService.Common.DTOs.Coach;
using GymRatService.Common.Enums;
using GymRatService.Repository.Entities;
using GymRatService.Service.Progression;

namespace GymRatService.Service.Mapping;

internal static class CoachMappings
{
    public static CoachRecentCardDto ToRecentCard(this CoachSuggestion card, WeightUnit unit) =>
        new(card.Kind, DescribeChange(card, unit), card.Status, DateOnly.FromDateTime((card.ResolvedAt ?? card.CreatedAt).UtcDateTime));

    private static string DescribeChange(CoachSuggestion card, WeightUnit unit)
    {
        if (card.Kind == SuggestionKind.Deload)
        {
            return "deload";
        }

        if (card.Kind == SuggestionKind.SwapExercise)
        {
            return $"swap {card.Exercise?.LocalizedName()} for {card.NewExercise?.LocalizedName()}";
        }

        List<string> changes = [];

        if (card.TargetSets is not null)
        {
            changes.Add(string.Create(CultureInfo.InvariantCulture, $"sets {card.BeforeTargetSets} to {card.TargetSets}"));
        }

        if (card.RepsMin is not null || card.RepsMax is not null)
        {
            changes.Add(string.Create(CultureInfo.InvariantCulture,
                $"reps {card.BeforeRepsMin}-{card.BeforeRepsMax} to {card.RepsMin ?? card.BeforeRepsMin}-{card.RepsMax ?? card.BeforeRepsMax}"));
        }

        if (card.WeightStepKg is not null)
        {
            changes.Add(string.Create(CultureInfo.InvariantCulture,
                $"weight step {WeightUnitConversion.FromKilograms(card.BeforeEffectiveWeightStepKg ?? card.BeforeWeightStepKg ?? 0, unit):0.##} to {WeightUnitConversion.FromKilograms(card.WeightStepKg.Value, unit):0.##} {WeightUnitConversion.Symbol(unit)}"));
        }

        if (card.RirMin is not null || card.RirMax is not null)
        {
            changes.Add(string.Create(CultureInfo.InvariantCulture,
                $"reps in reserve {card.BeforeRirMin}-{card.BeforeRirMax} to {card.RirMin ?? card.BeforeRirMin}-{card.RirMax ?? card.BeforeRirMax}"));
        }

        return string.Join(", ", changes);
    }

    public static CoachSuggestionDto ToDto(
        this CoachSuggestion suggestion,
        string workoutName,
        IReadOnlyDictionary<Guid, ExerciseCard> exerciseCards,
        IReadOnlyList<int> scheduledDays,
        int sessionCount) => new(
        suggestion.Id,
        suggestion.Kind,
        suggestion.WorkoutId,
        workoutName,
        suggestion.ExerciseId,
        suggestion.ExerciseId is { } exerciseId ? NameOf(exerciseCards, exerciseId) : string.Empty,
        suggestion.TargetSets,
        suggestion.RepsMin,
        suggestion.RepsMax,
        suggestion.Kind == SuggestionKind.SwapExercise ? null : suggestion.WeightStepKg,
        suggestion.BeforeTargetSets,
        suggestion.BeforeRepsMin,
        suggestion.BeforeRepsMax,
        suggestion.BeforeEffectiveWeightStepKg ?? suggestion.BeforeWeightStepKg,
        ToExerciseChanges(suggestion, exerciseCards),
        scheduledDays,
        sessionCount,
        suggestion.Rationale,
        suggestion.Status,
        suggestion.RirMin,
        suggestion.RirMax,
        suggestion.BeforeRirMin,
        suggestion.BeforeRirMax,
        suggestion.NewExerciseId,
        suggestion.NewExerciseId is { } newExerciseId ? NameOf(exerciseCards, newExerciseId) : null,
        suggestion.Basis,
        suggestion.Pattern,
        CoachEvidenceSerializer.Deserialize(suggestion.Evidence),
        suggestion.UserMessage);

    public static IEnumerable<Guid> ReferencedExerciseIds(this CoachSuggestion suggestion) =>
        SuggestionSnapshots.Deserialize(suggestion.BeforeExercises)
            .Concat(SuggestionSnapshots.Deserialize(suggestion.AfterExercises))
            .Select(snapshot => snapshot.ExerciseId)
            .Concat(suggestion.ExerciseId is { } exerciseId ? [exerciseId] : [])
            .Concat(suggestion.NewExerciseId is { } newExerciseId ? [newExerciseId] : []);

    private static IReadOnlyList<CoachSuggestionExerciseDto> ToExerciseChanges(CoachSuggestion suggestion, IReadOnlyDictionary<Guid, ExerciseCard> exerciseCards)
    {
        var before = Place(SuggestionSnapshots.Deserialize(suggestion.BeforeExercises));

        if (suggestion.Kind == SuggestionKind.DeleteWorkout)
        {
            return [.. before.Select(entry => ToDto(entry, exerciseCards, SuggestionExerciseChange.Kept))];
        }

        if (suggestion.Kind != SuggestionKind.ReplaceExercises)
        {
            return [];
        }

        var removed = before.ToList();
        var kept = new List<(PlacedExercise Previous, PlacedExercise Next)>();
        var added = new List<PlacedExercise>();

        foreach (var next in Place(SuggestionSnapshots.Deserialize(suggestion.AfterExercises)))
        {
            var previous = removed.Find(entry => entry.Snapshot.ExerciseId == next.Snapshot.ExerciseId);

            if (previous is null)
            {
                added.Add(next);
            }
            else
            {
                removed.Remove(previous);
                kept.Add((previous, next));
            }
        }

        var previousOrder = kept.Select(pair => pair.Previous.Position).Order().ToList();

        return
        [
            .. kept.Select((pair, rank) => ToKeptDto(
                pair.Previous,
                pair.Next,
                pair.Previous.Position != previousOrder[rank] && pair.Previous.Position != pair.Next.Position,
                exerciseCards)),
            .. removed.Select(entry => ToDto(entry, exerciseCards, SuggestionExerciseChange.Removed)),
            .. added.Select(entry => ToDto(entry, exerciseCards, SuggestionExerciseChange.Added)),
        ];
    }

    private static List<PlacedExercise> Place(IReadOnlyList<SuggestionExerciseSnapshot> snapshots) =>
        [.. snapshots.Select((snapshot, index) => new PlacedExercise(snapshot, index + 1))];

    private static CoachSuggestionExerciseDto ToKeptDto(
        PlacedExercise previous,
        PlacedExercise next,
        bool moved,
        IReadOnlyDictionary<Guid, ExerciseCard> exerciseCards)
    {
        var before = ToDto(previous, exerciseCards, SuggestionExerciseChange.Kept);
        var filled = next with
        {
            Snapshot = next.Snapshot with
            {
                RepsMin = next.Snapshot.RepsMin ?? before.RepsMin,
                RepsMax = next.Snapshot.RepsMax ?? before.RepsMax,
                WeightStepKg = next.Snapshot.WeightStepKg ?? before.WeightStepKg,
            },
        };
        var after = ToDto(filled, exerciseCards, SuggestionExerciseChange.Kept);

        return after with
        {
            PreviousTargetSets = before.TargetSets == after.TargetSets ? null : before.TargetSets,
            PreviousRepsMin = before.RepsMin == after.RepsMin ? null : before.RepsMin,
            PreviousRepsMax = before.RepsMax == after.RepsMax ? null : before.RepsMax,
            PreviousWeightStepKg = before.WeightStepKg == after.WeightStepKg ? null : before.WeightStepKg,
            PreviousPosition = moved ? before.Position : null,
        };
    }

    private static CoachSuggestionExerciseDto ToDto(
        PlacedExercise entry,
        IReadOnlyDictionary<Guid, ExerciseCard> exerciseCards,
        SuggestionExerciseChange change)
    {
        var snapshot = entry.Snapshot;
        var equipmentStep = exerciseCards.TryGetValue(snapshot.ExerciseId, out var card)
            ? WeightSteps.ForEquipment(card.Equipment)
            : WeightSteps.Other;

        return new CoachSuggestionExerciseDto(
            snapshot.ExerciseId,
            NameOf(exerciseCards, snapshot.ExerciseId),
            snapshot.TargetSets,
            null,
            snapshot.RepsMin ?? RepRanges.DefaultMin,
            null,
            snapshot.RepsMax ?? RepRanges.DefaultMax,
            null,
            snapshot.WeightStepKg ?? equipmentStep,
            null,
            entry.Position,
            null,
            change);
    }

    private static string NameOf(IReadOnlyDictionary<Guid, ExerciseCard> exerciseCards, Guid exerciseId) =>
        exerciseCards.TryGetValue(exerciseId, out var card) ? card.Name : string.Empty;
}
