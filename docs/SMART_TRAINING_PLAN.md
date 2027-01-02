# Smart training: targets, effort, coach suggestions

This file describes the current behaviour. A pull request that changes a rule changes the sentence here too.

Source: the research doc "GymRat UX priorities and niches research", ranked shortlist items 1, 2 and 3. Positioning: the free, web-first lifting log that tells you exactly what to lift next and why.

Three features ship together in one PR. They share one migration and one set of DTOs, so the code landed as one backend commit and one frontend commit; each feature section below is the review map:

1. Effort per set, add/remove sets mid-workout, copy last set (item 2, feeds the others)
2. Today's target per exercise by double progression (item 1)
3. Coach suggestions that the user confirms before anything changes (item 3)

Out of scope: pre-workout check-in, exercise swap, notes, PRs per rep range, CSV, PWA, plate calculator, mesocycles, time-based exercises, and any change to PR #25 files beyond what these features need.

The plan was challenged by a second agent. The decisions below are the agreed outcome. The "Decision log" at the end lists what changed and why.

## Shared decisions

- Effort is stored as reps in reserve (RIR), 0 to 3, optional. 3 means "3 or more". UI labels: Max (0), Hard (1), Good (2), Easy (3+). Logging a set never requires it.
- Each workout exercise has a rep range (`RepsMin`, `RepsMax`, default 8 to 12) and a weight step (`WeightStepKg`). The default step comes from the exercise's equipment: the stored default is barbell 2.5, dumbbell 2, machine and cable 5, anything else 1.25 (see `WeightSteps.cs`). The engine then uses a step learned from the person's own sets, see `LEARNED_WEIGHT_STEPS.md`.
- Weights are canonical kilograms in the database and API. A new load is the last working weight plus or minus whole steps, in kg; the frontend converts and rounds for lb display through `lib/weight`.
- "Last time" means the latest finished session of the user that has sets for that exercise, in any workout. The current workout's rep range and step always win; history only supplies weights, reps and RIR, judged against today's range.
- A workout can hold an exercise once (`ReplaceWorkoutExercisesRequestValidator`). Matching by exercise id and occurrence index only serves old rows.
- The coach never writes anything on its own. It only creates pending suggestions; only the user's Apply changes a workout.
- `PUT` sets carries the list the client believes the server has (`previousSets`), and a save that finds another list answers `SetsChanged`. An old page that does not send it still overwrites. One lock protects the session, and the call is idempotent. See decision record 010 (which replaced 005).
- Backend conventions: no code comments, `BusinessLogicException` with codes in `ErrorCodes` plus en and ro resx entries (all map to 400), Liquibase changeset, GUID v7 default from the database, `TimeProvider.System`, FluentValidation validators in `API/Validators` run by the global validation filter, `[Authorize]`, `response` and `userId` variables, endpoint integration tests only over HTTP.

## Feature 1: Effort per set and flexible sets

### Behaviour

- A done set shows an optional effort chip row (Easy, Good, Hard, Max). It can be changed while the session is open, and later in History.
- "Add set" appends a row prefilled from the previous row (copy last set). "Remove last" removes the last row if it is not done. The workout's planned set count does not change; only today's session does.
- "Last time" text shows effort when present.

### Data model

Migration `007-smart-training.xml`: `SessionSets.RepsInReserve integer null`, plus the served target columns from Feature 2.

### API

- `PUT /api/sessions/{id}/exercises/{exerciseId}/sets` body: `{ sets: [{ reps, weightKg, repsInReserve? }], target?: { weightKg?, reps, rirMin?, reason } }`.
- `SessionSetDto` gains `repsInReserve` (last-session and history).
- Validator: `RepsInReserve` 0 to 3 when present.

### UI

Approved mockup `docs/mockups/smart-training.png`, frame 1. `SetsCard` gets the effort row and the add/remove controls; `sets.ts` gets `effort`, `addDraft`, `removeLastDraft`.

### Tests

Integration: save with and without effort and read it back; effort -1 and 4 return 400 with a `RepsInReserve` error; saving more and fewer sets than planned persists exactly those. Validator unit tests. Frontend: `sets.test.ts` (add, remove, copy, effort in entries), `WorkoutExecutionPage` tests for add set, remove only an undone last set, choosing effort, and the PUT payload.

## Feature 2: Today's target per exercise

### Rules (double progression), in `ProgressionCalculator`

Replaced by ENG-04. Inputs: today's settings (`TargetSets`, `RepsMin`, `RepsMax`, `WeightStepKg`, `RirMin`, `RirMax`) and the rolling strength state of the exercise over its last 8 finished sessions. Sessions of another rep range do not count (07 PR 5): each session stores the `RepsMin` of its workout (`PlannedRepsMin`, also for lighter days and deloads). Of the loaded sessions, only those whose range is missing or within 2 reps of today's `RepsMin` are kept first, and the newest 8 of them feed the target, stall, deload and readiness rules. The estimate and confidence still use all sessions. When no session is left but the exercise has history, the target is `FirstInThisRange`: with a reliable estimate, the weight fitted for `RepsMin` at the middle of the zone, rounded down to the step grid and at most the last weight plus 10 percent (rounded down to the grid; decreases are not capped), reps `RepsMin`, `Hold`, detail `NewRepRange`; with a low-confidence estimate the last weight is kept. This replaces the one-step-lower rule of the work file. There is no lighter week, lighter day or deload offer, but an accepted deload applies. Thresholds are in `ProgressionRules` and `StrengthStateSettings`.

Coming back after a break (07 PR 7): measured from the newest session of the exercise to the start of the open session (or now), 28 days or more give no raise, the last weight at `RepsMin`; 56 days or more 10 percent lighter, 182 days or more 20 percent lighter, rounded down to the step grid, and the weight is kept when one step is more than 25 percent of it. Exercises without weight lower the reps by the same share. Confidence is Low with the reason `LongBreak`, and there is no lighter week, lighter day or deload offer. A gap of 28 days or more restarts the trend, so the sessions before the break are not read as a decline. The break never starts heavier than the normal target (the smaller of the normal target weight and the last weight is used), and the days away are counted from the newest session of the exercise in any rep range. The trend restart also delays lighter weeks for about four weeks after a break. Limit: someone who rotates an exercise in every 4 to 5 weeks counts as back from a break each time and gets no raise. The report is silent on long breaks, so the sizes (28, 56 and 182 days, 10 and 20 percent) are our own judgement, not research. The numbers are in `ProgressionRules` and `StrengthStateSettings`.

Assisted exercises (07 PR 8): the two assisted exercises (Assisted Pull-ups and Assisted Dips, ids in `AssistedExercises`) store the help as the weight, so less is better. The working help is the weight with the most sets in the last session. When every set at that help reached the top of the range, the help goes down one step (not below 0) and the reps go back to the bottom of the range. Two sessions in a row with typical reps below the range add one step of help. After a break the help is never lowered: from 28 days it stays, from 56 days it grows by 10 percent and from 182 days by 20 percent, rounded up to the step grid, and without help the reps are lowered by the same share. Ties between two weights with the same number of sets go to the smaller help. Known limits: assisted exercises have no plateau or lighter-week logic, one step can be half of the help when little help is left, at zero help and the top of the range there is no next step (the normal pull-up or dip takes over), and the progress chart gives no estimated one-rep max for these exercises (the help is not a load): `GET /api/exercises/{id}/progress` returns no points, counts every training day as omitted and sets `isAssisted`, so the page says "Not available for assisted exercises". The coach gets no trend for them (`NotEnoughData`) and `CoachPatternDetector` ignores the trend for them, so it never offers fewer sets or a swap because of the help; the joint ache and the frequent failure patterns, which do not read the weight, stay. The coach tool text says the weight is the help (`IncreaseWeight` means less help, `LoadReduced` more). The finish screen leaves assisted sets out of the volume and picks the best set by least help, then most reps. Training load, failure counts, records, the joint ache check and the deload timeline do not read the weight, and the target skips confidence, the stall response and the deload offer. The list is two fixed ids (`AssistedExercises`): an assisted exercise the user adds is not covered and is treated like a normal one. Otherwise the target is one rep more. They have no estimate, confidence, lighter week, lighter day, deload offer or set adjustment, and the target carries `isAssisted` so the banner says "less help".

Confidence reason `RepsTooHighForEffort` (07 PR 9): when the sets have effort ratings but every rated set has more than 12 reps, the estimate falls back to weight and reps and the banner says "Estimates above 12 reps are rough." with no tip to rate sets. The default weight steps (barbell 2.5, dumbbell 2, light dumbbell 1, stack 5, other 1.25 kg) live in `WeightSteps`, and `WeightStepSettings.DefaultStep` reads them, so the two tables cannot differ.
Mistyped weights (07 PR 6): before the strength state and the weight-step learner see the sets, `MistypedSetFilter` leaves out a set that is the only one at its weight, has no other weight at 70 percent of it or more in its session and whose one-rep maximum is more than 2 times the best of the earlier sessions, and a whole session whose best one-rep maximum is more than 3 times the earlier ones when at least 3 earlier sessions exist. It compares with the raw earlier sets. The logged sets are never changed or hidden; history shows what was typed. Targets never exceed `SetLimits` (2000 kg, 1000 reps), the same constants the validators use. In a rep range below 3 the working weight needs at least `RepsMin` reps, not 3.
1. No history: `NoHistory`, no weight, reps = `RepsMin`, so the UI says "Pick a weight, aim for 8 to 12".
2. Working weight = the heaviest load of the last session done for at least 3 reps (any load if none). If the typical reps at that load are below `RepsMin`, the heaviest lighter load whose typical reps reach it is used instead, when it has more sets than the heavy load and is at least 70 percent of it, or has as many sets, is within 10 percent of the top and was done after it. With more sets, a load also qualifies when its typical reps miss the range but are higher than those of the heavy load. Working sets = all sets at the working weight. Typical reps and effort = the lower median of the working sets. A single set more than 8 times heavier than every other load, next to at least two other loaded sets, is ignored as a typing mistake.
3. Hold when any of these is true: typical reps below `RepsMin`; typical RIR below `RirMin`; at least two limit sets; or a limit set in this session and in the one before at the same weight. A limit set is one where reps done plus reps left are fewer than `RepsMin` + `RirMin`; an Easy set never is, an unrated set is one below `RepsMin`, and a set without weight only at RIR 0. So 60x12 at RIR 0 is not a limit set in the default zone and a session of such sets at the top of the range raises the weight, while a typical RIR below `RirMin` still holds when the sets did not all reach `RepsMax`. A lighter set done after the working weight counts by the same rule. Same weight, reps = typical reps clamped to the range, or `RepsMin` when such a lighter set exists. These lighter sets count only when there are at least as many of them as sets at the working weight, and then block any weight increase, so one drop set after several working sets is ignored. Known limits: a failed attempt above the working weight is ignored; with as many heavy sets as working sets the heavy load stays when the heavy sets come last, or in either order when the other load is more than 10 percent lighter; and repeated warm-ups of at least 70 percent can become the working load before fewer sets that miss the range with fewer reps.
4. Stalled (ENG-07): the reason of a Hold or AddRep target is Stalled when `StallDetector` finds a stalled trend; an IncreaseWeight target never is. See "Stall detection" below. Two holds in a row at one working weight no longer set the reason, but they still allow the lighter load in rule 5.
5. Lighter load: on a second Hold in a row at one working weight, or Hold with typical reps below `RepsMin`, when the estimate is RIR-adjusted, not a lower bound and not low confidence, and the load fitted for `RepsMin` at the target RIR is lower. At most two steps and about 10 percent down (always at least one step, and no reduction when one step is more than 25 percent of the load); reps = `RepsMin`. The reason stays Hold or Stalled and `reasonDetails` has `LoadReduced`.
5a. Realistic raise (07 PR 3): a raise (the typical set at `RepsMax` and no set more than one rep short, or the early raise by estimate) needs the next weight to be realistic. Reps to failure at the next weight, from the typical set (`last * (30 + reps + left) / next - 30`), must be at least `RepsMin` + `RirMin` (at least `RepsMin` for unrated sets). Unrated sets may also raise when the step is at most 5 percent of the weight, and any sets when the step is at most 10 percent and two sessions in a row at this weight had every set at `RepsMax`, unrated or Easy. Otherwise the target is AddRep with typical reps + 1, above `RepsMax` if needed, and the detail `StepTooLarge`. When every set reached `RepsMax` + `RepsAboveRangeToRaiseAnyway` (4) reps and the reps to failure at the next weight are at least `RepsMin`, the raise is made on the reps alone. When they are not, the target is a Hold at the same weight and reps with `StepTooLarge`, so the target never asks for reps without end (the coach can later propose a smaller step or a wider range). The raise on reps alone is off when any loaded session at the next weight or higher had typical reps below `RepsMin`. If the first session after a raise on reps alone (a raise that failed the normal realistic check) has typical reps below `RepsMin`, the target goes back at once to the newest lighter weight done in range (`LoadReduced`). After a raise the reps are the reps to failure at the new weight, rounded down, minus `RirMax`, minus 1, inside the range. When the 25 percent guard blocks a drop, typical reps are below `RepsMin` and the session before was a hold at the same weight, the target goes back to the newest lighter weight that was done in range (reps done there, `LoadReduced`). For exercises with added bodyweight (equipment Bodyweight) a raise or a drop is one step, with no fitted weight, a drop on the second hold below the range or at two or more reps below it, down to 0, and the 25 percent guard does not apply.
5b. Easy and too-heavy starts (07 PR 4): when `RirMax` equals the Easy rating (3), typical effort of 3 left with typical reps at least `RepsMin` counts as easier than the zone, so a reliable estimate (three sessions) that supports the next weight raises it by one step (`EasierThanTargetEffort`). When the last session has no ratings, typical reps are `RepsMin` - 3 or fewer and that weight was never done in range and no set reached `RepsMin`, the weight is lowered at once from an estimate by reps and load, by about 10 percent and at least one step (`LoadReduced`); nothing when one step is more than 25 percent of the weight. Rated sessions keep the earlier rule.
6. IncreaseWeight: the typical set reached `RepsMax` and no set was more than one rep short of it (12, 12, 11 counts, 12, 12, 10 does not; 07 top-of-range rule, also used for "earned a raise" and the held-at-the-top exception); or typical effort was easier than `RirMax` and a reliable estimate supports the next load. One step, or two for some beginners (see "Personalised rates"); the new load is the last working weight plus whole steps (`ProgressionCalculator`, `WeightGrid.Round`), unless that would add less than half a step. Reps = `RepsMin`.
7. AddRep: otherwise. Same weight, reps = typical reps + 1 inside the range.
8. Bodyweight (working weight 0): never IncreaseWeight. Reps = typical reps + 1 with no cap, or Hold. When the typical reps left of the last session are below the lowest target effort (every set to failure), the held reps are cut: typical reps + reps left - target reps in reserve, at least 1 (12 reps at RIR 0 gives 10, 5 gives 3); the lighter day uses the same cut, and the banner says "Do fewer reps and stop with some left." Without ratings nothing changes.
9. Sets = `TargetSets`, unless a stall response applies. See "Stall responses" below.

The target RIR is the middle of the zone, rounded up.

### Stall detection (ENG-07)

`StallDetector` is pure and works on one exposure per session of the strength state: the working weight, typical reps and effort from rule 2, the set count and total reps. The effort of a session counts only when at least half of its working sets logged it. Thresholds are in `StallDetectionSettings`.

- Comparable to the latest exposure: both bodyweight or both loaded; typical RIR at most 2 apart when both logged it; and the same load, or typical reps at most 2 apart.
- Better or worse: a heavier load is always better. At the same load, by reps plus RIR (reps alone when either has no RIR); one rep counts. With equal typical reps and effort and the same number of sets, one more total rep is also better. A lighter load is better only when its RIR-adjusted Epley value rises by the minimum change (2 percent for beginners, 1 percent for the others; see `ProgressionProfileSettings` and "Personalised rates").
- A decline is an exposure worse than both comparable exposures before the decline (or the only one there is).
- New best: an exposure better than each of the 3 comparable exposures before it. Repeating a session is never a new best, and returning to the usual level after a lighter day or a bad session is not one either (up to 2 such sessions in a row).
- States, in this order: `NotEnoughData` (fewer than 3 comparable exposures); `Stalled` after two declines in a row, both at typical RIR 1 or lower, the second not better than the first; `Stalled` when there are at least 4 comparable exposures, none of the last 3 is a new best, at least 3 exposures have passed since a heavier load, the latest is not a first decline and the lifter is not climbing (better than the session before, twice in a row), and the latest and at least 3 of the last 4 have typical RIR 0 to 2; `Declining` when the latest is a decline; `Progressing` when one of the last 3 is a new best or the latest is better than the one before; otherwise `Flat`.
- No stall is called from low-confidence data: without logged effort, or with Easy (3 or more, so the real reserve is unknown), a flat run stays `Flat` with the evidence `NotEnoughEffortData`. After six comparable sessions with that evidence (08 PR 8, `StallResponseSettings.SessionsForFlatWithoutEffort`) the unchanged target gets the detail `FlatWithoutEffort` and the banner adds "The same for several sessions. Rate your sets, so the app can tell a plateau from sets that are too easy."; weight, reps and sets do not change, and one more rep or a rating removes it.
- Only the `Stalled` state reaches the API, as the `Stalled` reason. The other states and the evidence are for ENG-08.
- While the same session repeats and the older history stays within the 8-session window, `Stalled` does not switch off again. Known limits: when older sessions leave that window while the same session repeats, a rare history can lose `Stalled` for a session or two; a climb back after a drop or lighter sessions can read `Stalled` while it is below or at the earlier best, already on its first rise (`100x11` three times, `100x8`, then `100x9`, all at RIR 2) or when it pauses; three or more lighter sessions followed by the old level read as a new best; dates are ignored, so a flat run can span a long break; sessions that alternate a heavier and a lighter load can hide a flat trend; failed sets at a lighter load than the working weight are not part of the trend.
- For ENG-08: one `Stalled` reading is not steady enough to change a prescription. It needs its own guard before it changes load or sets, for example never while a climb is still below the earlier best, and never on a single reading. A noisy plateau switches the label on and off: in a review simulation at 100 kg and RIR 2 with 9 or 10 reps at random, sessions 8 to 16 were `Stalled` 70 percent of the time and switched about 2.6 times per history.

### Stall responses (ENG-08)

Mockup `docs/mockups/GR-ENG-08-stall-responses.png`. `StallResponseCalculator` is pure and changes the target after `ProgressionCalculator`. Thresholds are in `StallResponseSettings`. The saved workout is never edited, and nothing new is stored: the state comes from the session history and the served target reason saved with each set.

- Fewer sets: `TargetSets` minus a third, rounded (3 to 2, 4 to 3, 5 to 3, 6 to 4, 8 to 5), never below 1. Two planned sets become one, which is more than the 25 to 40 percent of the backlog.
- Lighter day (`ReducedLoadAndVolume`): the last two sessions were at the same working weight and each had at least two limit sets (reps plus reps left below `RepsMin` + `RirMin`; with `RirMin` 0 only missed reps count). Fewer sets, and one weight step less at `RepsMin`, or the lighter load of rule 5 when that is lower. Off the step grid the drop is at least half a step. No load cut for bodyweight, or when one step is more than 25 percent of the load. It applies to the next session of the exercise, however late, and ends when a session served with it is finished.
- Lighter week (`ReducedVolume`): the trend is `Stalled` both with and without the latest session, so one reading is never enough, the latest session is not better than either of the two comparable sessions before it, and the target is neither a weight increase nor a lighter load of rule 5. Two readings on identical sessions need 5 flat sessions, one more than the 3 to 4 of the backlog.
- Until a session is served with it, the lighter week waits for the next session of the exercise, with no end date, for 28 days after the latest session. The week is 6.5 days (08 PR 3) from the start of the first session served with it (`reliefEndsAt`), so weekly training gets one lighter session when the next one starts 7 days later or more. A served session 7 days or more after the first, or after three other sessions, starts a new week.
- Weight and typical reps are those of the latest session before the week starts, and of the session before the week while it runs, with fewer sets. When the target of rule 3 is a hold, or a lighter day was served during the week, neither weight nor reps go above the normal target. Two struggling sessions in a row give a lighter day inside the week.
- A new lighter week starts at least 27.5 days after the start of the last one (`MinimumTimeBetweenLighterWeeks`), so one plateau gets at most one lighter week in 28 days.
- Outside a running week the lighter day is checked first. After a session served with either reason, three sessions must pass before a new response starts.
- Sessions served with `ReducedVolume` or `ReducedLoadAndVolume` (`ReliefReasons`) are left out of the stall trend. They still count for the strength estimate and the working load. The deload reason is in `ReliefReasons` too, and deload sessions are also left out of the estimate.
- The user can ignore the suggestion: "Do all sets" adds the planned sets back. The served reason is saved all the same. A lighter week session done with all the planned sets (or more) counts as a normal session for the trend, the running week and the unbeaten check (08 PR 3, `SessionStrengthPoint.WasLighter`), but it still starts the pause of 28 days between lighter weeks. A lighter day stays a lighter session with all sets, because its weight was lower. The planned sets are today's plan stamped on the whole history (`StrengthState.WithPlannedSets`), because the stored set snapshot is empty for sessions served a lighter target; a session from before a plan change can be misjudged. A stalled exercise whose lighter week was done in full still gets a deload offer after 6 more sessions (`SessionsAfterRefusedLighterWeek`), counted from the first such week in the trend window; the "Not now" pause limits it. The count of normal sessions in the trend window and the "last session was lighter" guard of the deload offer keep reading `IsRelief` on purpose: a lighter week done in full is still a lighter week by its served reason. Both windows are 6.5 days, so a Monday and Sunday plan can get a lighter session on the Sunday of the same week; a weekly plan gets each weekday once whatever the minute; the stall response is measured from the start of the open workout.
- The dashboard counts the suggested sets of a session in progress, so after "Do all sets" an exercise shows as complete at the suggested count until more sets are saved.
- Known limits: a session whose targets did not load saves no reason, so the screen's suggestion is not recorded; a climb below the earlier best that pauses for two sessions reads as a lasting stall; the week is rebuilt from the last 8 sessions of the exercise, so with more sessions than that inside one week the end date can move later.

### Reactive deload (ENG-09)

Mockup `docs/mockups/GR-ENG-09-reactive-deload.png`. The deload is per exercise and only ever offered: it starts when the user accepts. `DeloadCalculator` is pure; thresholds are in `DeloadSettings`. The saved workout is never edited. Table `Deloads` stores what cannot be derived: the answer, the trigger and the window.

- Offer: the stall trend is `Stalled`, the target is not a weight increase, the latest session was not a lighter one and is at most 28 days old, and either there were two declines in a row at high effort (`RepeatedDeclines`), or the stall lasts (two readings, no climb) although there was a lighter session and no session since the latest one beat all the training before it, where a lighter load with a higher RIR-adjusted Epley value (the minimum change of the level) also counts, however far apart the reps are (`StallAfterRelief`). So a first stall gets the ENG-08 lighter week, and the deload follows only when that did not help. The offer can appear next to a new lighter week. When the planned sets cannot be cut (one planned set), a lasting stall alone is enough for `StallAfterRelief` (the offer carries `withoutLighterWeek` and the card says "No clear progress over several sessions."). After a break of 28 days or more the trend, the stall and the joint ache count start again with the first session back, over all sessions of the exercise.
- Deload prescription, from the last session that was not a lighter one: half the sets, rounded up; reps 2 under the typical reps and at most `RepsMin` (bodyweight: three quarters, at least one rep less); about 10 percent less load on the step grid, at most 15 percent or else one step, and no cut when one step is more than 25 percent of the load. Weight and reps never exceed the normal target. The target effort moves to at least RIR 2, one above `RirMin`, up to 3, so no set ever suggests a heavier load.
- Window: it waits up to 28 days for a session of the exercise and runs 6.5 days (08 PR 3) from the start of the first one with saved sets. Weekly training therefore gets one deload session when the next one starts 7 days later or more. A session already open at acceptance is part of it, unless it already has sets of the exercise; then it starts with the next one, even if those sets are removed. Removing all sets of the session that started the window puts the deload back to waiting, or marks it cancelled when it was already ended. It ends by itself.
- Ending early: before the first session it is cancelled. Later the window is cut at that moment; an open session without sets of the exercise stays outside it.
- Declining or cancelling hides the offer until 21 days and 3 sessions of the exercise have passed.
- Sessions inside a window are left out of the strength estimate, the working load and the stall trend, and the 8-session window is filled with other sessions. After a deload the stall trend, the stall responses and the next offer only see sessions from its start on, so nothing fires on the old stall. `Deload` is also in `ReliefReasons`.
- Training load (ENG-12), progress charts, records and history still include deload sessions.
- Housekeeping (08 PR 7): the list of waiting and running deloads leaves out a deload that has not started when the exercise is in none of the user's workouts (it shows again when the exercise returns, within its 28 days); a running deload stays listed. When the first sets of a session are saved with the served reason `NoHistory`, a waiting deload expires instead of starting its week, so earlier sessions that were deleted do not hide the next ones.
- Known limits: a heavier set logged during a deload week does not count for targets; a session that already had sets of the exercise keeps its normal target; an offer rests on the last 8 sessions, so a lighter session no longer supports `StallAfterRelief` once it, or all the training before it, has left that window.

### Joint ache or soreness (ENG-14)

- After a session, the rating prompt lists the exercises done and lets the user flag any that left a joint achy or sore. It is optional and an unanswered exercise counts as no ache. Flags can be changed for 48 hours after the session.
- If an exercise was flagged in 2 of its last 3 sessions (sessions before the latest accepted deload do not count, nor sessions older than 28 days; two sessions of one UTC day count once, flagged when one of them is), the app offers that exercise's deload with the trigger `JointAche`, even when the load is still rising. Declining the joint ache offer starts its own pause (`DeloadTimeline.AcheDeclinedAt`, records with the `JointAche` trigger only; an old record without a trigger is not one), and declining another kind of deload does not hide it. The ache is checked before the last-session guard, so it is offered after a lighter week too. While the rule is met the weight is held (`TargetModifier.JointAcheHeldWeight`: "The weight stays while this exercise keeps hurting."), also after "Not now"; extra reps stay allowed, and the raise comes back when fewer than 2 of the latest 3 sessions are flagged, so usually after two clean sessions (flagged, flagged, clean still holds the weight; flagged, clean, flagged, clean releases it after one). Nothing else changes until the user accepts.
- The coach sees only the trigger and the pattern `RepeatedJointAche`, never a free text. It may propose a variant swap or the offered deload, and must not diagnose or name a cause. Wording points to a doctor or physiotherapist.
- The flags are health data: they are in the data export (`sessions[].jointAches`) and are deleted with the session or the account.

### Readiness and fatigue modifiers (ENG-13)

Mockup `docs/mockups/GR-ENG-13-readiness-modifiers.png`. `TargetModifierCalculator` is pure and runs after the target, the stall response and the deload. Thresholds are in `ReadinessSettings` and `FatigueSettings`. Nothing new is stored; changeset `022-deload-readiness-trigger.xml` only allows the new deload trigger.

- Readiness is read from the open session, only for the targets of that session's workout. Low is 1 or 2. No readiness, or 3 to 5, changes nothing; high readiness never adds a jump.
- Low readiness (08 PR 2): the next step also stays (`ReadinessKeptStep`) when, at the strength of the last session, it leaves at least as many reps in reserve as the held target, or, without fatigue, at least the raised effort minimum. A weight raise is only kept when it leaves at least 4 reps (`MinimumRepsLeftToKeepAStep`) (the 4 is our own judgement from the replay of 120 sessions, the report is silent on it): tired days cost strength, and in the grid below a lower limit gave false raises at zero growth. An extra rep is not limited. Known limit: someone who reports low readiness at every session still rarely moves up, because the step rarely leaves 4 reps; a comparison of the score with that person's usual one is a possible follow-up. The line says "The next step still fits today, so it stays." Otherwise the older rule below applies. With a range of 5-5 the held target is still the easier one.
- Low readiness can only make a target easier. A weight increase becomes a hold at the last working weight and typical reps (clamped to the range), and an extra rep is dropped. The target effort moves one up (`RirMin` and `RirMax`, at most 3), also for the set-to-set advice. Sets are unchanged.
- Strong trend (`ReadinessKeptStep`): the increase or extra rep stays and only the effort is raised in two cases. For an increase, the session before reached the top of the range with every working set at the same weight, was not a hold, and neither it nor the latest session was a lighter one; easy effort alone in the session before does not count. For an extra rep (`AddRep` targets only), each of the last two sessions was better than the one before and none of the three was a lighter session. Stalled targets never keep the step. Recent fatigue cancels this.
- Deload targets and first-time targets are left alone.
- Recent fatigue: the ENG-12 seven-day load is at least 1.3 times the average of the weeks with training in the last 28 days (the average divides by those weeks, not by 4; only when that comparison is available), or the exercise had 3 or more RIR 0 sets in the last seven days (not when the plan itself allows 0 reps in reserve), or 2 of the latest 3 sessions of the exercise within 28 days hit the limit early (08 PR 4). `earlyLimitSessions` counts sessions. It is reported on stalled and lighter targets, next to a deload offer and when it cancels a strong trend. On its own it never changes a number.
- Deload trigger `DeclinesWithLowReadiness`: today's readiness is low and the last two comparable sessions are both declines, at any or no logged effort. The other offer conditions of ENG-09 apply, and the two ENG-09 triggers win when they hold.
- Stall trend: readiness logged with past sessions changes nothing; every session counts as it did before.
- `ExerciseTargetDto` gains `modifiers` (`ReadinessHeldWeight | ReadinessHeldReps | ReadinessKeptStep | ReadinessRaisedEffort | RisingLoad | RepeatedFailures`), `adjustedRirMin` and `adjustedRirMax`.
- Refresh: the workout screen reloads the targets after each saved readiness answer. A failed reload keeps the shown targets and says so. Sets already filled in are not rewritten.
- Known limits: readiness counts only while its session is open; an increase held for readiness is saved as `Hold`, so exports do not say why; a lifter who always rates low gets a weight increase only when the session before the latest also reached the top of the range at that weight (the latest may earn the increase by easy effort alone); sessions repeated because of a readiness hold count in the stall trend, so they can bring a stall label and a lighter week sooner.

### Personalised rates (ENG-17)

`ProgressionProfileSettings` is one table keyed by the user's level (unset is Intermediate, through `TrainingLevels.Effective`) and the ENG-16 exercise class. `ProgressionRules.PersonalisedFor` turns a row into the rules used by the target, the stall response, the deload offer and plan, the readiness modifiers and the coach trend. The level is read on each request, so a change applies at once and re-reads the same history. The saved workout and its weight step are never changed.

| Level | Exercise class | Largest jump | Flat stall |
| --- | --- | --- | --- |
| Beginner | Lower compound | 2 steps, within 10% of the weight | 1 session later |
| Beginner | Upper compound | 2 steps, within 5% of the weight | standard |
| Beginner | Other and unknown | 1 step | standard |
| Intermediate | Lower compound | 1 step | 1 session later |
| Intermediate | Other and unknown | 1 step | standard |
| Advanced | All | 1 step | 1 session later |

The minimum change in strength that counts as better is 2 percent for beginners and 1 percent for the others (`ProgressionProfileSettings`, `ProgressionRules`).

- The second step is added to an `IncreaseWeight` target only when every working set was rated at the target RIR or easier, there is no limit set, the latest session was not a lighter or deload one, no heavier set in it fell short of `RepsMin` or was harder than the target effort, the estimate is RIR-adjusted and not low confidence, and the load it fits for `RepsMin` at the target RIR reaches the two-step weight. Otherwise the increase is one step, as before. It never turns another target into an increase.
- Low readiness never keeps a two-step jump: a strong trend (`ReadinessKeptStep`) keeps one step. Recent fatigue alone changes no number, so it does not shrink the jump.
- A later flat stall means the flat rule of "Stall detection" gives `Stalled` only when the previous reading was also `Stalled` (by either rule), or was a flat run with too little effort data: 5 identical sessions instead of 4. The first lighter week follows one session later as well.
- The extra session applies only while no lighter or deload session is in the strength window. Once one is there, the stall has already outlasted a cut and the standard rules apply, so the next readings and the `StallAfterRelief` offer stay reachable at several sessions a week, where a lighter week takes much of the window. A repeated history then runs the standard stall, lighter week and offer cycle one session later. At four sessions a week the standard rules reach no offer in that cycle either (an ENG-09 window limit). The two-declines rule and the low-readiness deload trigger are the same for everyone. A longer comparison run was not used, because a repeated history could then switch `Stalled` off again.
- Deload and lighter-session prescriptions (sets, reps, load cut, effort), set-to-set advice and the strength estimate are the same for every profile. No per-exercise rep to load curves are used.
- Known limits: on a patient profile a flat run whose earlier sessions logged too little effort is called without the extra session; a failed heavier attempt in an earlier session does not stop a two-step jump; custom exercises have no movement pattern, so they get the Unknown class; sign-up preselects Intermediate, so a stored Intermediate may not be a deliberate choice; secondary muscles and equipment do not affect the class.

### Set-to-set load adjustment (ENG-06)

Mockup `docs/mockups/GR-ENG-06-set-load-advice.png`. After a done set, the next open set suggests a load for the remaining sets. The rules are computed by `SetAdjustmentCalculator` (thresholds in `SetAdjustmentSettings`) and sent with each target as `setAdjustment`, so the workout screen needs no request between sets. The screen only looks them up.

- `triggers` has one row per effort rating (RIR 0 to 3). A set is too hard when its reps are at most `lighterUpToReps`, that is when reps plus RIR fall short of `RepsMin` plus `RirMin`. A set taken to failure is only too hard when it also falls short of that sum. A set rated Easy (3 or more left) never gets a lighter rule, because Easy is only a lower bound.
- A set is too easy when its reps are at least `heavierFromReps`, worked out from the reps the target asks for (`target.reps`). Easy in a zone that reaches 3: `max(RepsMin, asked + TargetRepsInReserve - 2)`. A rating above `RirMax`: `max(RepsMin, asked + RirMax + 1 - rating)`. Any other rating: reps plus RIR above `RepsMax + RirMax`. A set done exactly as asked in a narrow zone keeps the weight. There is no rule at all when the target says to hold: a lighter day, a week with fewer sets, a deload offered, running or waiting for the next session, low readiness, a joint-ache hold, the first session back from a break (lighter advice stays), or a hold until the reps are reached. A first-ever session without history can still get a raise on low readiness, because its first weight is a guess.
- The size of a change follows the set just lifted. The screen fits the load for `RepsMin` at the target RIR from the reps plus RIR of that set with the Epley relation `fitted = weight × (30 + reps + RIR) / (30 + targetRepsToFailure)`, as a distance in whole steps. Lighter: at least one step, at most the larger of one step and `maximumLoadDropFraction` (10 percent) of the weight. When one step is more than that 10 percent, a drop needs a fit of at least half a step; otherwise the weight is kept and the screen says to stop with more reps left. Heavier: no raise when the fit is under half a step (a whole step when one step is more than 10 percent), at most the larger of one step and `maximumLoadRaiseFraction` (5 percent). Above `maximumFittedRepsToFailure` (12) reps, a change is one step.
- Session clamp: advice never moves further than the larger of 15 percent (`maximumSessionChangeFraction`) and one step from the first done set. For a raise the reference is the larger of that set and the target weight. Accepted changes cannot compound across sets.
- Warm-ups: a done set below 70 percent of the target weight (of the heaviest done set when there is no target weight), heavier than the set before it and with no working set before it, is a warm-up. A ramp goes on while each set is heavier than the warm-up before it and below 90 percent. A set rated Max or Hard is never a warm-up. A warm-up gets no advice, the next set shows the target, and the session limit starts from the first working set. Without a target weight the heaviest set so far is the reference, so a later heavier set can turn an earlier one into a warm-up.
- Bodyweight exercises store only the added weight and no body weight, so advice there is not fitted: one step down after a too hard set (never below no added weight), one step up after a too easy one, without the 25 and 15 percent limits and without new reps, so each easy set can add one more step. Added weight is carried to the next set up to the larger of 20 kg and 1.5 times the heaviest weight of the previous session. A first-ever added weight above 20 kg, with no previous plates, is therefore not carried to the next set. Only a set without added weight can be a warm-up. Assisted exercises get no set advice and have no warm-up sets.
- A raise or drop also works out the reps for the new weight from the same relation, at least `RepsMin` and at most the reps the target asks for. "Use" fills them in the open sets together with the weight. "Keep" leaves the reps alone, and the target saved with the sets stays the one in the banner.
- `repsMin` in `setAdjustment` is the lowest rep count the rules were made for (6 on a deload). The screen uses it for its texts and falls back to the target's range. The rules and the advice are checked against one table, `frontend/src/test/setAdviceTable.json`, by both the backend and the frontend tests. The backend test project links that file from the frontend folder, so a change to it runs on both sides.
- Deploy the backend before the frontend: an older API does not send the fit fields.
- Without effort there is no change, and the screen says the advice has low confidence.
- Early limit: a too hard set at RIR 0 among the first `earlySetCount` sets (every planned set but the last) flags the exercise for this session. The server works it out when sets are saved (`EarlyLimitCalculator`, `SessionsService`) and stores it with the planned sets, minimum reps and minimum effort of that day (changeset `025-session-early-limit.xml`). The screen still works it out by itself for display. The weight step is not stored, so a past session must not be judged from current workout settings.
- Nothing changes without a tap. A tap fills the open sets only. "Use" and "Keep" are not saved or exported, and the served target sent with the sets stays the one in the banner.
- The coach's `get_targets` tool leaves `setAdjustment` out to save tokens (see "Coach engine state").

### Served target

The client sends the target it showed with each sets PUT; it is stored on that exercise's rows as nullable `SessionSets.TargetWeightKg`, `TargetReps`, `TargetReason`. This lets us measure later whether people follow targets. It is never required.

### Data model

Same migration: `WorkoutExercises.RepsMin integer not null default 8`, `RepsMax integer not null default 12`, `WeightStepKg numeric(5,2) not null default 2.5` (existing rows are backfilled by equipment), check `RepsMin <= RepsMax`; `SessionSets.TargetWeightKg numeric(7,2) null`, `TargetReps integer null`, `TargetReason integer null`.

### API

- `GET /api/workouts/{id}/targets` returns one `ExerciseTargetDto { order, exerciseId, sets, repsMin, repsMax, weightKg, reps, reason, lastWeightKg, lastReps, confidence, estimateBasis, confidenceReasons, reasonDetails, setAdjustment, plannedSets, reliefEndsAt, deload, deloadOffer, modifiers, adjustedRirMin, adjustedRirMax, weightStepKg }` per position. `sets` is the suggested count and `plannedSets` the saved one. `reason`: `NoHistory | Hold | Stalled | IncreaseWeight | AddRep | ReducedVolume | ReducedLoadAndVolume | Deload`. Missing or foreign workout: `BLException_WorkoutsService_WorkoutNotFound`.
- `GET /api/deloads`: waiting and running deloads, standard filter and `PagedResult`. `POST /api/deloads` and `POST /api/deloads/decline` take `{ workoutId, exerciseId }` and need a current offer (`BLException_DeloadsService_DeloadNotOffered`); accepting returns 201 with the id. `POST /api/deloads/{id}/end` returns 204. Errors: `BLException_DeloadsService_DeloadNotFound` (missing or foreign), `BLException_DeloadsService_DeloadNotActive`.
- `PUT /api/workouts/{id}/exercises`: `WorkoutExerciseRequest` gains optional `repsMin`, `repsMax`, `weightStepKg`. When omitted, the values of the same exercise are kept; for a new exercise the defaults (with the equipment step) are used.
- `WorkoutExerciseDto` gains `repsMin`, `repsMax`, `weightStepKg`.
- Validator: `RepsMin` and `RepsMax` 1 to 30, `RepsMax >= RepsMin`, `WeightStepKg` one of 0.5, 1, 1.25, 2, 2.5, 5 (see `WeightSteps.cs`).

### UI

Approved mockup frames 1 to 3: target banner with reason chip and "Use target", target placeholders with last time as a secondary line, rep range inputs in the workout editor.

ENG-05 (mockup `docs/mockups/GR-ENG-05-target-banner.png`): the banner shows, in this order, the target with its target effort and last time, why it was chosen, and how reliable it is. The text comes from `reason`, `reasonDetails`, `confidence` and `confidenceReasons` in `targetExplanation.ts`; no estimated one-rep max is shown. First time and bodyweight targets have no confidence level. A target with `LoadReduced` never says to keep the weight. Later tasks add their offers and suggestions below the confidence block.

### Tests

Unit: golden table per rule (no history, mode with ties, typo set, hold on RIR 0, hold on miss, stalled, increase with rounding, add rep with cap, bodyweight), plus a generated grid theory over weights, reps, RIR and ranges asserting invariants: loaded targets never exceed `RepsMax`, the weight never drops, and the weight rises only on IncreaseWeight. Integration: each reason end to end with exact numbers; foreign workout; unfinished session ignored; only the latest sessions count; settings kept when omitted, including duplicates; invalid range or step returns 400; served target is accepted; kg and lb round trip through settings and targets. Frontend: banner per reason, "Use target", lb display rounding, editor range inputs and payload.

## Feature 3: Coach suggestions the user confirms

### Behaviour

- New coach tools: `get_exercise_history` (last sessions of one exercise with reps, weight and RIR), `get_targets`, and `propose_exercise_change`. The coach can propose new sets, rep range and step for one exercise in one of the user's workouts, with a rationale. It cannot apply.
- Each valid proposal becomes a pending suggestion returned with the reply. The chat renders a card with before and after, the rationale, and Apply / Not now. Apply changes the workout and announces the change; Not now dismisses. Both are final.
- Limits: at most one pending suggestion per workout exercise (a new one dismisses the old), at most 3 proposal attempts per chat turn, rejected ones included (later ones return a tool error; calls whose arguments cannot be bound never reach the tool and are not counted), suggestions expire after 7 days (marked `Expired` when the list is read; apply returns `NotPending`). Apply claims the suggestion and updates the exercise in one transaction, so concurrent applies cannot both succeed.
- Bounds: sets change by at most 1 from the current value, reps 1 to 30 with min not above max, step from the allowed list, at least one value present, rationale required (trimmed to 500).
- Stale check: a suggestion stores the before-values it was made against. Apply fails with `BLException_CoachService_SuggestionStale` if any occurrence of that exercise in the workout differs from them. Apply updates every occurrence.
- Proposals are logged. Tool output stays data to the model; the worst case of a manipulated proposal is a card the user still has to confirm.
- The system prompt says changes are only proposed and the user confirms them.

### Data model

Same migration, `CoachSuggestions`: `Id` uuid v7, `UserId`, `WorkoutId`, `ExerciseId` (FKs cascade), `TargetSets`, `RepsMin`, `RepsMax`, `WeightStepKg` (null = unchanged), `BeforeTargetSets`, `BeforeRepsMin`, `BeforeRepsMax`, `BeforeWeightStepKg` (not null), `Rationale varchar(500)`, `Status integer` (0 pending, 1 applied, 2 dismissed, 3 expired; sent to the client as the name), `CreatedAt`, `ResolvedAt`. Index `(UserId, Status)`.

### API

- `POST /api/chat/messages` response adds `suggestions: CoachSuggestionDto[]`.
- `GET /api/coach/suggestions`: pending, non-expired, standard filter and `PagedResult` (required for every list endpoint).
- `POST /api/coach/suggestions/{id}/apply` and `/dismiss` return 204. Errors: `BLException_CoachService_SuggestionNotFound` (missing or foreign), `BLException_CoachService_SuggestionNotPending` (resolved or expired), `BLException_CoachService_SuggestionStale`, `BLException_CoachService_ExerciseNotInWorkout`.

### UI

Approved mockup frame 4. Pending suggestions reload when the widget opens.

### Tests

Integration with `ScriptedChatClient`: a proposal returns a card and appears in the list while the workout is unchanged; apply changes it (read back with `GET /api/workouts/{id}`); dismiss leaves it unchanged; second apply returns `NotPending`; expired returns `NotPending`; another user gets `NotFound`; stale returns `Stale`; foreign workout, exercise not in workout, empty change, out-of-bound sets, invalid range, wrong-type and missing arguments, and a fourth proposal in one turn all give tool errors and no card; a second proposal for the same exercise dismisses the first; the history tool returns RIR. Unit: validators, filter, service. Frontend: card, apply and dismiss states, reload, error toast.

## Training load and failure counts (ENG-12)

`TrainingLoadService` (through `ITrainingLoadService`) computes this from logged history on each call. Nothing is stored and no endpoint serves it. Targets read it (ENG-13) and so does the coach (see "Coach engine state"). Thresholds are in `TrainingLoadSettings`.

- A session counts when it is finished. It falls in a window by its start time: the last 7 days, or the last 28 days, which include those 7.
- Load is session RPE times effective minutes (`SessionDuration`: the correction, else logged time up to 4 hours). Without a rating or a usable duration the load is unknown, not zero. Each window reports how many sessions lack a rating, how many lack a duration (a session can lack both), how many have a load, and the sum of the known loads (empty when there are sessions and none has a load).
- The comparison sets the 7-day load against the 28-day weekly average. It is given only when a finished session started 28 or more days ago, at least 3 of the 4 weeks have a session, and at least 80% of the sessions in each window have a load. A 7-day window without sessions is a load of 0. In the comparison only, a session with unknown load is estimated once: one from the last 7 days counts as the average of the known loads in those 7 days, and an older one as the average of all known loads in the 28 days. So the 28-day estimate contains the 7-day estimate, and the ratio cannot exceed 4. There is no ratio when the weekly average is 0.
- The ratio describes how dense the last week was. It does not predict injury and must not be presented as if it did.
- Failure sets are sets logged at RIR 0. They are counted per session, per window, and per exercise for both windows, next to the total sets and the sets without effort, so a low count with little effort data is visible.

## Coach engine state (ENG-18)

The coach's `get_targets` tool returns `{ exercises, trainingLoad }` as compact JSON. No number is computed by the model. Thresholds are in `CoachStateSettings`.

- Each exercise has `target` (the `ExerciseTargetDto` the app shows, without `setAdjustment` and empty lists, so `confidence`, `deload` and `deloadOffer` come with it), `trend` and `failures`, and while a deload is waiting or running `deloadTrigger`, the reason it was offered.
- `trend` is the ENG-07 reading of the same strength state as the target: `state`, `evidence`, `comparableSessions`, and for `Flat`, `Declining` and `Stalled` the latest 4 compared sessions as text (date in UTC, weight, typical reps, typical RIR when enough sets logged it, working sets). Lighter and deload sessions are left out, and it starts again after a deload; while fewer than 3 sessions that are not lighter or deload ones follow the restart, the trend carries `restartedAtDeload`. A stalled trend under an `IncreaseWeight` target, also one held for low readiness (`ReadinessHeldWeight`), is sent as `Flat`, because a weight increase is never a stall.
- `failures` counts sets and RIR 0 sets of the exercise in the last 7 and 28 days, across all workouts; `withoutEffort` is sent only when above 0.
- `trainingLoad` is the ENG-12 state: both windows, the comparison status, and the estimates and ratio only when it is `Available`. Loads are whole numbers. It is per user, not per workout.
- The system prompt tells the model to explain these findings, to say when advice rests on low confidence or thin effort data, to quote only numbers from tools or the user, never to read the ratio as an injury risk, and to propose no further cut while the engine is already responding (`ReducedVolume`, `ReducedLoadAndVolume`, `Deload` or a present deload). ENG-19 enforces this for proposals the user did not ask for.
- The size of the prompt, the tool descriptions and a `get_targets` result was measured when ENG-13 and ENG-18 were written and has changed since. Do not rely on old token figures: the limits are in `AiCoachSettings` and the README, and a message is also capped by `MaximumTokensPerMessage`.

## Coach proposals limited to detected patterns (ENG-19)

The server accepts a coach proposal only when it matches a pattern the engine found and stays inside that pattern's bounds, or when it is marked as a request from the user. The table is `CoachProposalPolicy`, the detection is `CoachPatternDetector`, and the thresholds are in `CoachProposalSettings`.

### Patterns

Read per exercise from the ENG-18 trend (personalised rules), the 28-day failure counts and the target. "Frequent failure" is at least 3 sets at RIR 0 that are also at least 25% of the sets with effort. While the engine is already responding (`ReducedVolume`, `ReducedLoadAndVolume`, `Deload`, or a deload waiting or running) there is no pattern, except that a repeated joint ache is checked first and is a pattern even then. Other structural changes are proposed only after the temporary response.

| Pattern | Detected when | May propose, one at a time |
| --- | --- | --- |
| `StalledAtLimit` | `Stalled` with frequent failure or repeated high-effort declines | 1 set fewer; wider rep range; higher target RIR; variant swap |
| `Stalled` | any other `Stalled` | shifted rep range; next smaller weight step; variant swap |
| `DecliningAtLimit` | `Declining` with frequent failure | 1 set fewer; higher target RIR |
| `FrequentFailure` | frequent failure with any other trend | higher target RIR |
| `RepeatedJointAche` | the joint-ache trigger is repeated for the exercise | a variant swap, or the deload when it is offered |
| `DeloadOffered` | the target carries a `deloadOffer` | that deload |

Bounds: a rep range end moves at most 4; a wider range keeps both old ends inside it; a shifted range is not narrower; each target RIR end goes up by at most 1 within 0 to 3; the weight step goes to the next smaller allowed one. A rising training load is shown as evidence and never makes a pattern by itself.

One finding backs one change. After a pattern-based card is applied, the exercise (and for a swap, the variant) has no pattern in that workout until 3 finished sessions with that exercise (`MinimumSessionsAfterChange`) started after the card was applied; each of the two is released by its own training. A dismissed card keeps its kind of change refused for that exercise until a finished session of it follows. This holds for `get_targets`, new proposals and applying other pending cards, so the bounds cannot be chained on the same sessions. The engine's own deload offer stays available.

A variant is a catalog exercise (not custom, not archived) with the same main muscle and movement pattern that is not in the workout yet. A swap keeps sets, reps and target effort, and takes the default step of the new equipment when the equipment differs.

### What the user asked for

The server cannot tell a request from the coach's own idea, so it does not trust the model to prove it. The mechanism is:

- The model passes `requestQuote`, the exact words of a message of the user that asks for the change; agreeing to the coach's idea does not count. The server checks that the quote has at least 8 characters and is found in a message of the user in this chat (the current or an earlier one; spaces and case are ignored). A quote that is not found counts as no request.
- The model must pass a found `requestQuote` for a change without a matching pattern. Without it the proposal is rejected (`NoDetectedPattern` or `ChangeNotSupportedByPattern`).
- Such a card is always labelled "Your request", never "From your training", and shows the quote, which the server has found in the user's own messages (up to 300 characters). The model cannot make up that text.
- Today's bounds still apply: sets within 1, reps 1 to 30, the allowed steps, target RIR 0 to 3.
- Replacing a workout's exercise list and deleting a workout always need a found `requestQuote`. Creating and renaming a workout stay direct, with at most 7 per reply.
- A deload is never available on request alone: it needs the engine's offer.

A model that passes a quote wrongly gets no card, because the quote must be in the user's own messages, and a card changes nothing until the user applies it.

### Cards and apply

- Every exercise card stores its basis, pattern and evidence (compared sessions, repeated declines, sets at failure out of sets with effort, rising load, confidence, and the offer for a deload). The app words it; the coach's rationale is shown separately.
- Apply keeps the stale check, now including the target effort zone. A pattern-based change or swap is also checked against the engine again, and a deload against the same offer; otherwise the card expires with `SuggestionOutdated`.
- Applying a deload card accepts the offer like the button in the app.

### Coach tools

`get_targets` adds `proposals { pattern, changes, variants }` per exercise when something may be proposed (up to 3 variants, same equipment first). `propose_exercise_change` gains `rirMin`, `rirMax` and `requestQuote`; `propose_exercise_swap` and `propose_deload` are new. For a person who uses pounds the coach speaks in pounds: weights and weight steps in tool results and proposals are in lb (a field name ends in `Kg` or `Lb`), and the server converts them to kilograms.

The size of the prompt and of a `get_targets` result grew with this change. The coach tools are described in compact form to keep a message inside its token cap; see `AiCoachSettings` for the current limits.

### Data model

Changeset `023-coach-patterns.xml`: `CoachSuggestions` gains nullable `RirMin`, `RirMax`, `BeforeRirMin`, `BeforeRirMax`, `NewExerciseId` (FK, cascade), `Basis` (0 pattern, 1 user request), `Pattern` (0 to 5, as in the table above; changeset `026-joint-ache.xml` widened the check), `Evidence` (JSON) and `UserMessage varchar(300)`. `Kind` adds 3 swap and 4 deload. All of it is in the data export and is removed with the account.

## Delivery

1. Plan and approved mockup.
2. F1, F2, F3 backend with tests; then frontend; coverage at or above 90 percent; `dotnet test`, `npm run lint`, `npm test`, `npm run build` clean; manual check in the preview browser.

## Decision log (challenge round)

| Topic | Outcome |
| --- | --- |
| Split into 3 PRs | One PR as asked; backend and frontend commits, reviewed per feature section |
| Working weight | Mode of weights, ties to heavier (was heaviest) |
| Deload | `Stalled` after two holds (replaced by trend detection in ENG-07); coach proposes, no auto deload |
| Step | Default by equipment; reset to RepsMin kept (standard double progression) |
| Range precedence | Today's workout settings win |
| Served target | Stored in nullable session set columns now |
| Bodyweight, kg/lb | Reps-only progression at 0 kg; round-trip tests |
| PUT sets | Last-write-wins kept (replaced by decision record 010) |
| RIR scale | 0 to 3, 3 = 3+ |
| Coach safety | 1 pending per exercise, 3 per turn, 7-day expiry, stale check per occurrence, ±1 set |
| Tool reliability | Tests for malformed and duplicate arguments |
| Paging | Kept, required by conventions |
| Tests | Golden tables and invariant grid; no e2e framework, manual browser check |
| Duplicates | Not allowed; a workout holds an exercise once |
