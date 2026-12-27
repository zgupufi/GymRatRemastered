# Workout engine redesign: task backlog

Finished in December 2026 and kept for its reasoning. Do not follow the rules or the task list below. The current rules are in `AGENTS.md`, the current behaviour is in `docs/SMART_TRAINING_PLAN.md`.

**Sources.** The Consensus report "Phased Redesign of the Gym Progression Engine" (called "the report" below), `docs/WORKOUT_ENGINE_AND_AI_COACH.md` in the project library, and the code on `main` at `54612b1` (2026-11-30).

**About the evidence.** The "Basis" lines repeat the report's claims and citations. The cited papers were not checked independently. The report says its evidence supports the direction more strongly than any exact number, so treat every threshold here as a tunable default. Several citations are indirect for a gym app (soccer, taekwondo, futsal), one is a preprint (Marzagao, 2026), and one has no author (2003).

**Goal.** Replace the 2-session, modal-weight, lowest-rep rule with an autoregulated engine: rolling RIR-aware strength estimate, trend-based stalls, reactive deloads, optional readiness and fatigue inputs, personalised rates, and a coach limited to bounded changes.

## Rules for every task

These come on top of `CLAUDE.md.draft`.

- Branch from `feature/workout-engine-v2`, and open every ENG pull request against that branch, not `main`. "Merged" in the dependencies below means merged into it.

- The engine stays deterministic C# in `GymRatService.Service/Progression`. No AI computes a number.
- Calculation logic is pure and unit-tested. All thresholds live as named values in one engine settings type per concern, never as scattered literals.
- Phases 1 and 2 compute state from logged history on each request. Store only what cannot be derived.
- Every DB change is a **new** Liquibase changeset in `database/changelog/changes`, included in `db.changelog-master.xml`. Never edit an applied one. The last one today is `015-custom-exercises.xml`. Take the next free number when you rebase, because parallel tasks may add changesets.
- New user data must also appear in the data export (`ExportService`) and be removed with the account.
- Any UI change needs a Figma mockup made with `.claude/skills/AppleDesignSkill.md`, approved by rafael **before any UI code**. Backend work in the same task may proceed while the mockup waits.
- Backend rules: DTOs only, FluentValidation, error codes with en and ro resx, GUID v7, integration tests through HTTP, coverage at least 90 percent. No code comments.
- Run each task through the zupertech pipeline (plan, tests first, security and configuration gates, verification). This file is a backlog, not an implementation plan, so those gates have not run for any task.

## Facts about the current code that change the design

1. **"Easy" means RIR 3 or more.** The UI offers Easy (3), Good (2), Hard (1), Max (0), the validator allows 0 to 3, and `docs/SMART_TRAINING_PLAN.md` defines Easy as "3+". An estimate from a RIR 3 set is therefore a lower bound. It must not count as an exact 3, and "too easy" can only be detected when the target RIR is below 3.
2. **There is no warm-up or drop-set flag.** Working sets and back-off sets must be inferred from load and order.
3. **Unknown target reasons are mislabelled.** `TargetBanner.tsx` shows any unknown `reason` as "Add a rep". A new `ProgressionReason` value must ship together with its frontend label. The reason is also saved on each set and exported, so never renumber existing values.
4. **Epley already exists in two places** (`SessionsService`, `SessionsRepository`) plus the frontend `sets.ts`, all without RIR. The progress chart and PRs use it.
5. **Exercise class data is partial.** `ExerciseCard` has `MainMuscle`, `Equipment`, `SecondaryMuscles` and a nullable `MovementPattern` whose default is `Push`. Custom exercises may be classified wrongly.
6. **`TargetSets` is ignored by the calculator**, and the user has no training level or bodyweight stored.
7. **Bodyweight sets are logged as 0 kg**, so they have no meaningful e1RM and keep a rep-based path.

## Overview

| Id | Task | Phase | Depends on | Mockup first | Start now |
|---|---|---|---|---|---|
| ENG-01 | Set quality scoring and RIR-adjusted e1RM | 1 | none | No | **Yes** |
| ENG-02 | Rolling strength state per exercise | 1 | 01 | No | No |
| ENG-03 | Target effort zone per exercise | 1 | none | **Yes** (editor) | **Yes** |
| ENG-04 | New next-session target engine | 1 | 02, 03 | No | No |
| ENG-05 | Show confidence and the "why" of a target | 1 | 04 | **Yes** | No |
| ENG-06 | Set-to-set load adjustment during a workout | 1 | 04, 05 | **Yes** | No |
| ENG-07 | Trend-based stall detection | 2 | 04 | No | No |
| ENG-08 | Stall responses: lighter load or fewer sets | 2 | 05, 07 | **Yes** | No |
| ENG-09 | Reactive deload | 2 | 08 | **Yes** | No |
| ENG-10 | Pre-session readiness 1 to 5 | 3 | none | **Yes** | **Yes** |
| ENG-11 | Post-session RPE and duration | 3 | 10 (same table and flow) | **Yes** | No |
| ENG-12 | Rolling internal load and failure count | 3 | 11 | No | No |
| ENG-13 | Readiness and fatigue modifiers in the engine | 3 | 09, 10, 12 | **Yes** | No |
| ENG-14 | Soreness and joint-ache signal (optional) | 3 | 09, 11 | **Yes** | No |
| ENG-15 | Self-declared lifter level | 4 | none | **Yes** | **Yes** |
| ENG-16 | Exercise class profile | 4 | none | No | **Yes** |
| ENG-17 | Personalised progression and stall rates | 4 | 09, 13, 15, 16 | No | No |
| ENG-18 | Coach reads engine state and states uncertainty | 5 | 07, 09, 12 | No | No |
| ENG-19 | Coach proposals limited to detected patterns | 5 | 17, 18 | **Yes** | No |

---

## Phase 1: rolling strength and RIR-aware targets

### ENG-01. Set quality scoring and RIR-adjusted e1RM

- **Goal.** Score every logged set by how informative it is, and estimate a set-level max only where that is defensible.
- **Basis.** RIR accuracy is worse far from failure and in high-rep sets (Zourdos 2019; Remmert 2023; Halperin 2021; rated strong). Reps plus RIR approximates reps to failure (Zourdos 2015; Ribeiro 2024). No single 1RM equation is best for all lifts, so e1RM is a control variable and not a literal truth (Yavuz 2025; Ribeiro 2024).
- **Backend.** New pure types in `Progression`. Quality is High for RIR 0 to 2 with 3 to 10 reps, Medium for RIR 3 or 11 to 12 reps, and Low for missing RIR, more than 12 reps, or a back-off or drop set. When rules overlap, the lowest quality wins. Reps below 3 are not covered by the report; default to Medium. Compute RIR-adjusted e1RM only for sets with logged RIR 0 to 3, using Epley on `reps + RIR`, returning the weight itself when that sum is 1. Mark RIR 3 results as a lower bound. Sets without RIR get a reps-and-load score flagged low confidence. Sets at 0 kg get no e1RM. Include the inverse function (load for a target of reps plus RIR). Define and test the back-off and drop heuristic.
- **Frontend.** None. The progress chart and PRs keep plain Epley.
- **DB.** None.
- **Dependencies.** None.
- **Mockup.** No.
- **Done when.** Table-driven unit tests cover every quality boundary, RIR missing and 0 to 3, 0 kg, and the round trip between e1RM and load. No behaviour change in the app.

### ENG-02. Rolling strength state per exercise

- **Goal.** Build one estimated state per user and exercise from the last 6 to 10 finished sessions.
- **Basis.** Single sessions are noisy, and real change shows against short rolling baselines (Nunes 2026; Räntilä 2025; Suchomel 2021). All top working sets should count, weighted by quality, so one weakest set cannot dominate.
- **Backend.** Raise the lookback in `SessionsService` and `GetRecentSetsAsync` (default window 8, bounds 6 to 10). Select top working sets without the "most common weight wins" rule, so a heavy top set is kept. Aggregate set estimates into a quality-weighted session estimate, then a recency-weighted rolling estimate. Output the estimate, confidence (High, Medium, Low, with reasons), per-session points for trend analysis, and counts of exposures and of RIR 0 sets. Choose and document the weights and decay. Check the query cost for a workout with many exercises and a long history.
- **Frontend.** None.
- **DB.** None expected. If an index is needed, add it in a new changeset.
- **Dependencies.** ENG-01.
- **Mockup.** No.
- **Done when.** Tests cover 0, 1, 2 and more than 10 sessions, an unfinished session, one outlier session, mixed weights, and history with no RIR. Targets shown to users are unchanged.

**ENG-02 defaults.** The history window is the 8 newest finished sessions of an exercise, bounded to 6 to 10. Top sets are those with a load less than 10 percent below the heaviest load done for at least three reps (the heaviest load when no set has three, or when that load is under 70 percent of the heaviest one, so a warm-up is not taken for the working load). A session value is the mean of its top sets, weighted High 1, Medium 0.6 and Low 0.25. Each session has two values that are never mixed: RIR-adjusted, and reps-and-load. The rolling estimate uses the RIR-adjusted values when one of the three newest sessions with a load has one, unless the result is only a lower bound below the reps-and-load result. It uses reps-and-load otherwise. A RIR 3 set is a lower bound in both series: next to exact values it counts only when it is above their mean, and an estimate built only from such values is marked as a lower bound. A lower bound that does not count also stays out of the outlier limit. ENG-04 must not lower a target because of a lower-bound estimate.

A session weighs 0.8 to the power of its age in sessions, times the mean quality weight of its sets. With at least three counted values, each is limited to 10 percent around the weighted median; the trend points keep the original values. Confidence is low with no estimate, fewer than three counted sessions, or an estimate that does not use effort data. It is medium with fewer than five counted sessions, effort data in under half of the sessions, a lower-bound estimate, no high-quality set, or inconsistent sessions, and high otherwise. Every reason that applies is returned. Bodyweight sessions count as exposures, and every RIR 0 set is counted. The repository selects the recent finished session ids for all exercises in one query, then loads their sets in a second one. The target calculator still uses two sessions.

### ENG-03. Target effort zone per exercise

- **Goal.** Give each workout exercise a target RIR next to its rep range, for example 6 to 8 reps at RIR 2, or 8 to 12 reps at RIR 1 to 3.
- **Basis.** Next load should be predicted from target reps plus target RIR rather than from rep records (Zourdos 2015; Helms 2016; Jukić 2024).
- **Backend.** Add `RirMin` and `RirMax` to `WorkoutExercise`, its requests, DTOs, validators (0 to 3, min not above max) and mappings. When a request omits them, keep the existing values, as the rep range does today. Check that coach replace cards and their before and after snapshots keep the values. Coach editing of the zone belongs to ENG-19.
- **Frontend.** Target RIR control in the workout editor, shown with the effort words users already know.
- **DB.** New changeset: two non-null integer columns with a default of 1 to 3 and a check constraint.
- **Dependencies.** None.
- **Mockup.** Yes.
- **Done when.** Integration tests cover save, omit-keeps-value, invalid zone and coach replacement. The engine does not read the zone yet, so say that in the UI mockup review or release both with ENG-04.

### ENG-04. New next-session target engine

- **Goal.** Replace the rule tree: pick the load on the user's step grid that best fits the rolling estimate for the target reps and RIR, using double progression with bounded autoregulation.
- **Basis.** The report's main finding: the weakest-set, two-session rule ignores trend and uncertainty (Suchomel 2021; Greig 2020; Steele 2022). Rep progression and load progression both drive adaptation, so load need not rise at every chance (Plotkin 2022; Chaves 2024). Success is more load at similar reps and RIR, or more reps at similar load and RIR.
- **Backend.** Rewrite `ProgressionCalculator` on top of ENG-02 and ENG-03. Add reps inside the range first, then add load. Bound the change per exposure (default: one step up, and a limited step down). With low confidence or no RIR, fall back to reps and load, and never raise load by more than one step. Treat RIR 3 estimates as lower bounds. Repeated RIR 0 or failed reps must not raise the target. Keep a rep-based path for 0 kg. Keep `NoHistory`. Extend `ExerciseTargetDto` with optional confidence, estimate basis and reason details. **Keep the existing reason values** in this task, including `Stalled` with its current meaning until ENG-07. Update the `get_targets` tool description if its meaning changes.
- **Frontend.** Regenerate API types only. Existing banner and "Use target" keep working.
- **DB.** None.
- **Dependencies.** ENG-02, ENG-03.
- **Mockup.** No.
- **Done when.** A scenario suite of realistic multi-session histories records old and new targets side by side, so rafael can review the differences in the PR. It includes the known gaps: 10, 8, 6 reps at one weight, a heavy single top set, missing RIR, and a weight drop.

### ENG-05. Show confidence and the "why" of a target

- **Goal.** Let the user see why a target was chosen and how reliable it is.
- **Basis.** RIR is useful but imperfect, and advice built on sparse or weak logs should say so (Steele 2017; Halperin 2021; Russo 2025). e1RM should not be shown as literal truth.
- **Backend.** Only small DTO additions if ENG-04 left gaps. Send structured reason codes, not sentences.
- **Frontend.** `TargetBanner`: confidence indicator, short explanation, the target RIR, and a hint on how logging effort improves the target.
- **DB.** None.
- **Dependencies.** ENG-04.
- **Mockup.** Yes. Cover high and low confidence, first time, bodyweight, kg and lb. Design the banner so ENG-06, ENG-08 and ENG-09 can add states to it.

### ENG-06. Set-to-set load adjustment during a workout

- **Goal.** After a completed set misses the effort zone, suggest a slightly higher or lower load for the remaining sets.
- **Basis.** RIR and RPE can guide set-to-set loading (Helms 2018; Zourdos 2015). Early failure costs more recovery (Refalo 2023; Sousa 2024).

| Signal | Action |
|---|---|
| Target reps at target RIR | Keep the load |
| About 1 RIR too easy | Slightly more on the next set |
| About 1 RIR too hard | Slightly less on the next set |
| RIR 0 early in the exercise | Flag session underperformance, suggest less load |
| No RIR | No effort-based change, mark low confidence |

- **Backend.** The service owns the rules. Recommended shape: the target response carries the precomputed easier and harder loads and the trigger rules, so the workout screen needs no request between sets and keeps working on a poor connection. Confirm this in the task plan. Derive the underperformance flag from saved sets.
- **Frontend.** Suggestion on the next set in `SetsCard` and `SetEditor`. It never overwrites a done set and never applies without a tap. Check resume and the offline save queue.
- **DB.** None by default. If the accepted per-set suggestion must be exported, the existing per-set target fields need review, with a new changeset for any new column.
- **Dependencies.** ENG-04, and ENG-05 (same UI files).
- **Mockup.** Yes.
- **Note.** With the default zone of 1 to 3, "too easy" can never be detected, because Easy stores 3.

## Phase 2: stalls and deloads

### ENG-07. Trend-based stall detection

- **Goal.** Replace the session-pair "Stalled" label with a trend rule.
- **Basis.** Flag a stall when there is no meaningful improvement across 3 to 4 comparable exposures, or two declines while effort stays high (Nunes 2026; Räntilä 2025). Only compare like with like, because load and rep relationships vary by exercise and context (Nuzzo 2023).
- **Backend.** Pure detector over ENG-02 points. Comparable means same exercise, similar rep band and similar effort zone, inferred from performed sets. Define "meaningful improvement" as a tunable threshold. More reps at the same load and RIR counts as progress. Output states such as Progressing, Flat, Declining, Stalled, NotEnoughData, with evidence. Do not call a stall from low-confidence data alone. Switch the `Stalled` reason to this rule.
- **Frontend.** Only the new wording of the existing Stalled hint. Any new state shown in the UI waits for ENG-08.
- **DB.** None.
- **Dependencies.** ENG-04.
- **Mockup.** No, unless the visible hint changes. A copy change is a UI change, so then it needs approval.

### ENG-08. Stall responses: lighter load or fewer sets

- **Goal.** A stall must change the prescription instead of only holding.
- **Basis.** Autoregulation should respond to fatigue and stagnation (Larsen 2021; Helms 2020; Bell 2025). Volume is often the first lever, especially on multi-joint lower-body lifts (Sousa 2024). Small load cuts keep the intended strain (Zourdos 2015; Mann 2010).
- **Backend.** Choose between a small load cut and fewer sets. Flat at high effort for 3 to 4 comparable sessions: reduce volume by 25 to 40 percent for one week. Repeated RIR 0 or failed reps: less load and volume next exposure. The target now returns a set count based on `TargetSets`, never below 1, without editing the saved workout. State when the change ends, derived from history. Add any new reason values at the end of the enum.
- **Frontend.** Banner states and labels for each new reason. The set cards follow the suggested set count, and the user can ignore it.
- **DB.** None if the one-week state can be derived. Otherwise add it in a new changeset, designed so that ENG-09 can reuse it.
- **Dependencies.** ENG-05, ENG-07.
- **Mockup.** Yes.

### ENG-09. Reactive deload

- **Goal.** Suggest, run and end a 5 to 7 day volume-led deload.
- **Basis.** Deloads reduce volume first, sometimes load or effort, and are used when fatigue builds or performance stalls (Bell 2022, 2023; Rogerson 2024; rated moderate). Evidence does not support a fixed deload every N weeks (Coleman 2024). Reduced training can be better than a full stop for short-term strength (Tavares 2017; Pancar 2026).
- **Backend.** Triggers from the stall detector. The user accepts or declines, and the engine never starts a deload alone. While active, keep exercises and frequency, cut sets and reps, raise target RIR within the 0 to 3 scale, and cut load only modestly. It ends automatically and can be ended early. Declining sets a cooldown. **Deload sessions must be excluded from the rolling estimate and stall detection**, or the deload itself looks like a decline. Endpoints to accept, decline and end, with ownership checks.
- **Frontend.** Offer card, active-deload state in the banner and dashboard, end-early action.
- **DB.** New changeset, for example a `Deloads` table (user, exercise, status, trigger, start, end, created and resolved times).
- **Dependencies.** ENG-08.
- **Mockup.** Yes.
- **Decide in the task.** Per exercise (recommended first version) or a whole-week deload.

## Phase 3: readiness and fatigue

All new inputs are optional and never block starting or finishing a workout.

### ENG-10. Pre-session readiness 1 to 5

- **Goal.** Record how ready the user feels before a session.
- **Basis.** Self-reported recovery informs later load and perceived difficulty. It supplements performance data and does not replace it (Sansone 2023; Bertschy 2021; Haddad 2017).
- **Backend.** Optional readiness on session start, or a small update endpoint on the open session. Validate 1 to 5.
- **Frontend.** A skippable one-tap prompt when a session starts, including the resume case.
- **DB.** New changeset: nullable `Readiness` on `WorkoutSessions` with a check constraint.
- **Dependencies.** None. Collecting early gives ENG-13 real data.
- **Mockup.** Yes.

### ENG-11. Post-session RPE and duration

- **Goal.** Record session RPE 0 to 10 about 30 minutes after the session, plus a usable duration.
- **Basis.** Session RPE times duration is a cheap, validated internal-load measure (Haddad 2017; Tibana 2018; Albuquerque 2026).
- **Backend.** Endpoint to set RPE on the user's own finished session, with a time window (default 48 hours), and a way to list the session still waiting for a rating. Review `DurationSeconds`: a forgotten open session would inflate load, so define how duration is bounded or corrected.
- **Frontend.** The app has no push notifications, so show an in-app prompt the next time the user opens it after about 30 minutes. Allow rating right away and record when it was given. Allow correcting the duration.
- **DB.** New changeset: nullable `SessionRpe` and `SessionRpeRecordedAt`, plus a separate duration override if correction is allowed.
- **Dependencies.** ENG-10, only because both change the same table, DTOs and session flow.
- **Mockup.** Yes.

### ENG-12. Rolling internal load and failure count

- **Goal.** Compute 7-day and 28-day internal load and count RIR 0 sets per exercise and per session.
- **Basis.** Rolling load helps explain underperformance and spot dense weeks (Haddad 2017; McLaren 2016; Chen 2022). Failure raises fatigue and recovery cost (Refalo 2023; Sousa 2024).
- **Backend.** Pure calculator and service: load is RPE times minutes. Report how many sessions lack RPE, and treat them as unknown, not zero. Compare 7 days with the 28-day weekly average only when coverage is sufficient. Expose it to the engine and later the coach. Use an injected `TimeProvider` or an explicit "now" so windows are testable. Do not present the ratio as an injury predictor.
- **Frontend.** None. A load chart would be a separate task with its own mockup.
- **DB.** None. Derive from sessions and sets.
- **Dependencies.** ENG-11.
- **Mockup.** No.

### ENG-13. Readiness and fatigue modifiers in the engine

- **Goal.** Use readiness, load and failures as modifiers of targets and deload triggers.
- **Basis.** Low readiness should shrink load jumps or cap effort, not override a strong trend (Suchomel 2021; Maleš 2025). Two declining sessions plus low readiness is a deload-week trigger (Haddad 2017; Maleš 2025; rated moderate).
- **Backend.** Low readiness can only make a target easier: smaller or no jump, or a higher target RIR. Missing inputs change nothing. High readiness never forces a jump. Add the "two declines plus low readiness" trigger and use rising load as stall context. Return which modifier fired. Define how targets refresh after readiness is entered.
- **Frontend.** Explain the adjustment in the banner.
- **DB.** None beyond ENG-10 and ENG-11.
- **Dependencies.** ENG-09, ENG-10, ENG-12.
- **Mockup.** Yes.

### ENG-14. Soreness and joint-ache signal (optional)

- **Goal.** Let repeated soreness or joint ache suggest a deload or an exercise swap.
- **Basis.** The report's fourth deload trigger, rated weak to moderate (Rogerson 2024; Bell 2022). It is not in the report's minimal input model.
- **Backend.** Optional simple flag, optionally tied to an exercise. A repeated flag offers a deload, and ENG-19 may propose a variation. No diagnosis and no medical advice. Pain wording points the user to a professional.
- **Frontend.** One optional control on the post-session prompt.
- **DB.** New changeset. This is health data, so cover export, account deletion and what the coach may see.
- **Dependencies.** ENG-09, ENG-11.
- **Mockup.** Yes.
- **Start only after rafael confirms he wants this input.**

## Phase 4: personalisation

### ENG-15. Self-declared lifter level

- **Goal.** Let users set Beginner, Intermediate or Advanced.
- **Basis.** Novices progress faster and advanced lifters much slower (Kraemer and Ratamess 2005; ACSM progression models 2009; Steele 2022).
- **Backend.** Level on the user profile, with validation. Unset behaves as Intermediate. It is separate from the exercise `Difficulty` field.
- **Frontend.** Selector in Settings with a plain description of each level.
- **DB.** New changeset: nullable `TrainingLevel` on `Users`.
- **Dependencies.** None. It has no effect until ENG-17, so the mockup copy must not promise one.
- **Mockup.** Yes.

### ENG-16. Exercise class profile

- **Goal.** Classify each exercise as lower or upper body, and compound or isolation.
- **Basis.** Lower-body and multi-joint lifts cost more recovery and may need slower progression and looser stall limits (Sousa 2024; Micke 2025). Rep to %1RM relationships differ between exercises (Nuzzo 2023).
- **Backend.** Pure classifier from `MainMuscle` and `MovementPattern` (`ExerciseClassifier`). Secondary muscles and equipment are not inputs, because neither changes the class of any seeded exercise, so later tasks must not assume they are used. Audit the seeded catalog, because `MovementPattern` defaults to `Push`. Define a neutral fallback for unknown and custom exercises.
- **Frontend.** None. Letting users classify custom exercises would be a separate task with a mockup.
- **DB.** Only if the audit finds wrong catalog data: fix it in a new changeset.
- **Dependencies.** None.
- **Mockup.** No.

### ENG-17. Personalised progression and stall rates

- **Goal.** Vary progression thresholds, load changes and stall windows by level and exercise class.
- **Basis.** Larger expected e1RM change and steps for beginners, smaller for advanced lifters (Kraemer 2002, 2005). More generous stall limits for heavy compound lower-body work (Sousa 2024). One conversion does not fit all lifts (Nuzzo 2023).
- **Backend.** One profile table in code, keyed by level and class, used by the target engine, the stall detector and the deload rules. Express larger jumps as whole multiples of the user's `WeightStepKg`, and never change their saved step. Per-exercise rep to load curves are not specified by the report, so do not invent them. Extend the scenario suite from ENG-04.
- **Frontend.** None.
- **DB.** None.
- **Dependencies.** ENG-09, ENG-13 (same engine files), ENG-15, ENG-16.
- **Mockup.** No.

## Phase 5: coach aligned to the engine

### ENG-18. Coach reads engine state and states uncertainty

- **Goal.** Give the coach the engine's findings so it explains them and does not guess.
- **Basis.** The coach should read validated engine outputs and say when advice rests on weak data (Suchomel 2021; Helms 2020; Washif 2025; Steele 2017).
- **Backend.** Extend `get_targets`, or add one compact state tool: confidence, trend, stall evidence, failure count, load summary and deload status. Update the system prompt to explain the evidence, state low confidence and never invent numbers. Keep the payload small: the budget is 30,000 tokens per day and tool schemas are sent on every call. Measure tokens before and after. Notes stay stripped. Test with `ScriptedChatClient`.
- **Frontend.** None.
- **DB.** None.
- **Dependencies.** ENG-07, ENG-09, ENG-12.
- **Mockup.** No.

### ENG-19. Coach proposals limited to detected patterns

- **Goal.** The server allows a proposal only when it is bounded and matches a pattern the engine found.
- **Basis.** The coach may edit rep range, set count, weight step, deload suggestion or exercise variant when a detected pattern supports it (Suchomel 2021; Helms 2020; Washif 2025). Example: a stalled compound lower-body lift with frequent RIR 0 and rising load leads to fewer sets or a wider rep range (Sousa 2024; Bartolomei 2024).
- **Backend.** A pattern-to-allowed-change table, enforced in code and not only in the prompt. Keep the existing bounds (sets within 1), add bounds for rep range and target RIR changes, and add deload and variant-swap proposals. Variants come from the catalog with a matching muscle and pattern. Cards keep the stale check and need confirmation, as in ADR 009. Rationale includes the evidence and confidence. Decide explicitly what the coach may still change when the user asks and no pattern exists. Recommended: allow direct user requests under today's bounds, and gate only coach-initiated progression advice, noting that the server cannot reliably tell the two apart without a defined mechanism. Designing that mechanism is part of this task.
- **Frontend.** New or changed suggestion cards.
- **DB.** New changeset for new `CoachSuggestion` fields.
- **Dependencies.** ENG-17, ENG-18.
- **Mockup.** Yes.

---

## Dependency order

```
ENG-01 → ENG-02
ENG-02 + ENG-03 → ENG-04
ENG-04 → ENG-05 → ENG-06
ENG-04 → ENG-07
ENG-05 + ENG-07 → ENG-08 → ENG-09

ENG-10 → ENG-11 → ENG-12
ENG-09 + ENG-10 + ENG-12 → ENG-13
ENG-09 + ENG-11 → ENG-14 (optional)

ENG-15, ENG-16, ENG-09, ENG-13 → ENG-17
ENG-07 + ENG-09 + ENG-12 → ENG-18
ENG-17 + ENG-18 → ENG-19
```

| Wave | Tasks that can run in parallel |
|---|---|
| 1 (now) | ENG-01, ENG-03, ENG-10, ENG-15, ENG-16 |
| 2 | ENG-02, ENG-11 |
| 3 | ENG-04, ENG-12 |
| 4 | ENG-05, ENG-07 |
| 5 | ENG-06, ENG-08 |
| 6 | ENG-09 |
| 7 | ENG-13, ENG-14, ENG-18 |
| 8 | ENG-17 |
| 9 | ENG-19 |

The waves show the earliest point each task can start. A task starts when its own dependencies are merged, not when the whole earlier wave is done. ENG-06 and ENG-08 both change the execution screen, and ENG-07 and ENG-08 change the engine, so whoever merges second rebases carefully.

**Order of value.** The report ranks the phases 1 to 5. If capacity is limited, run ENG-01 to ENG-04 first. ENG-10, ENG-15 and ENG-16 are free to start but give users nothing from the engine until later tasks.

## Open product decisions

Each has a default, so no wave 1 task is blocked.

| # | Question | Default used above | Affects |
|---|---|---|---|
| 1 | Does the engine change prescriptions automatically? The report calls this its biggest open question. | Targets stay suggestions. Deloads need acceptance. | 06, 08, 09 |
| 2 | Is the lifter level self-declared with three options? | Yes | 15 |
| 3 | Should "Easy" be split to tell RIR 3 from 4 or more? | No. Treat Easy as 3 or more. | 01, 03, 06 |
| 4 | Collect soreness and joint ache? | Not until confirmed | 14 |
| 5 | Deload per exercise or a whole week? | Per exercise first | 09 |
| 6 | Default target effort zone for existing exercises? | RIR 1 to 3 | 03, 04, 06 |
| 7 | Should the progress chart and PRs use the RIR-adjusted estimate? | No, they stay as they are | 01 |

## Not in this backlog

Velocity-based training (the app has no velocity input), automatic 1RM testing, fixed-calendar deloads, per-exercise conversion curves learned from data, push notifications, and a training-load chart.
