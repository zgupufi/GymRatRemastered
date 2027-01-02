# Learned weight steps

## Rules
1. Equipment defaults. kg: Machine 5, Cable 5, Barbell 2.5, Dumbbells 1 below 10 kg else 2, others 1.25. lbs: Machine/Cable 10, Barbell 5, Dumbbells 2.5 below 20 lb else 5, others 2.5.
2. Learning per user and exercise, in the user's display unit, returned as exact kg.
   - Votes: non-zero changes between consecutive logged sets with a weight in a session, in the order they were performed (warm-ups are not told apart), and between consecutive sessions' top working weight. Last 8 sessions of the exercise. Only sets logged after the release (cutover) count. A change of 0 is not a vote.
   - Each change votes for every candidate it is a whole multiple of. Candidates kg {5, 2.5, 2, 1.25, 1, 0.5}, lbs {10, 5, 2.5, 1}.
   - A small change proves that small steps exist, a big one proves nothing. A step larger than the default (or the chosen step) is learned only from changes of the top weight between sessions, and only from increases of at most 1 times that step. A smaller step may come from any change, but only from changes of at most 2 times the default or chosen step. Changes that are too big count in neither the votes nor the coverage, so warm-up sets and a heavy and a light day do not teach a larger step.
   - Pick the largest candidate covering at least 80 % of changes. Smaller than the default needs at least 3 votes, larger needs 2. Otherwise the default.
3. Coach SmallerStep: accepted step stored with accepted-at; overrides default and learning; only votes after acceptance count; replaced once 3 of those agree on a different step. CoachProposalPolicy reads the effective step.
4. Arithmetic: everything is last ± k*step. Fraction-based weights (fitted, deload, reduced) round on a grid offset by the last weight, not zero.
5. Keep the 25 % max single-step drop guard and its "step down is too big" message.
6. No UI field. WeightSteps.Allowed aligned with the candidate list. Changeset 024 adds WorkoutExercises.WeightStepChosenAt (set for steps that differ from the old equipment default) and moves the other Machine/Cable rows from 1.25 to 5.
7. Frontend +/- stepper and set advice use the effective step from the target DTO.

## Tests
Mixed +5/+10 cable learns 5; steady +2 dumbbell learns 2; one odd change among many keeps the step; typo 110→108→110 does not shrink; single weight → default; lbs round trip 100→110→120 lb; deload at 30 kg with 5 kg step; SmallerStep accepted then overridden.
