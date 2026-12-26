INSERT INTO "Users" ("Id", "Email", "PasswordHash", "PasswordSalt", "FirstName", "CreatedAt")
VALUES ('01990000-0000-7000-8000-000000000001', 'ci-seed@example.test', 'x', 'x', 'Ci', now());

INSERT INTO "Workouts" ("Id", "UserId", "Name", "CreatedAt")
VALUES ('01990000-0000-7000-8000-000000000002', '01990000-0000-7000-8000-000000000001', 'Seed workout', now());

INSERT INTO "WorkoutSessions" ("Id", "UserId", "WorkoutId", "StartedAt", "FinishedAt", "DurationSeconds")
VALUES ('01990000-0000-7000-8000-000000000003', '01990000-0000-7000-8000-000000000001', '01990000-0000-7000-8000-000000000002', now() - interval '1 hour', now(), 3600);

INSERT INTO "SessionSets" ("Id", "SessionId", "ExerciseId", "SetNumber", "Reps", "WeightKg")
SELECT '01990000-0000-7000-8000-000000000004', '01990000-0000-7000-8000-000000000003', "Id", 1, 8, 60 FROM "Exercises" ORDER BY "Name" LIMIT 1;
