# GymRat: rules for coding agents

Read `docs/ARCHITECTURE.md` first. The reasons for larger choices are in `docs/decisions`.

## Branches
- Branch from `main` and open the pull request against `main`. Title: task id, colon, what changes. Example: `FIX-23: Keep the joint-ache swap card usable`.
- Never work in a checkout that holds someone else's uncommitted changes. Use your own clone or worktree.
- Ask the owner about open product or design questions. Do not pick silently.
- Merge your own pull request only when `main` enforces required checks (see `gh api repos/{owner}/{repo}/branches/main/protection`; without protection the owner decides about every merge), the review has nothing left, and the branch is up to date with `main` with a full green run on that exact commit. Two pull requests that are green alone can break `main` together, and a merge goes live within minutes.

## Backend
- Calls go controller, service, repository. Controllers return DTOs, never entities.
- Every controller has `[Authorize]`. Only the sign-in actions and the health endpoint opt out.
- An action reads `User.GetUserId()`, passes it to the service, puts the result in `response` and returns it. The service checks ownership. Someone else's item gives the same "not found" error as a missing one.
- Business errors: throw `BusinessLogicException` with a code from `ErrorCodes`. Add the text to both resource files, English and Romanian. All of them answer 400.
- Every request body and filter needs a validator in `API/Validators`. It is registered automatically. Coach tools call `IInputValidator` themselves.
- Use `TimeProvider`, never `DateTime.Now` or `DateTime.UtcNow`.
- The table of exercises is `ExerciseCards` and it also holds private exercises. Read it through `ExerciseCardsRepository`, which filters by owner.
- No code comments. The only exception is one line that gives a reason the code cannot show.

## Database
- Every change is a new file in `database/changelog/changes`, included in `db.changelog-master.xml`. List the folder to find the next free number, and check open pull requests for the same number.
- Update the constant with the newest changeset id (`SchemaVersion.NewestChangeset`). A test fails if you forget.
- Never edit an applied changeset or a seed CSV file. Liquibase compares checksums and the production migration would stop. Correct data with a new changeset.
- Ids are UUID v7 made by the database (`uuid_generate_v7()`).
- New user data must appear in the export (`ExportService`) and be deleted with the account.

## Frontend
- API calls go through `src/api/client.ts`. Weights are kilograms everywhere except on screen; convert only through `src/lib/weight.ts`.
- Each new page needs a test that calls `expectNoA11yViolations`.
- A visible change gets a Figma mockup first, with a copy in `docs/mockups`. No need to wait for approval.
- After a change to a DTO, an enum or a controller signature: `dotnet build` in `backend`, then `npm run generate:api` in `frontend`. Commit both generated files.

## Checks before a pull request
- Backend: `dotnet test backend/GymRatService.sln`. The PostgreSQL tests are skipped unless `GYMRAT_TEST_POSTGRES` holds a connection string; CI runs them.
- Frontend, in `frontend`: `npm run lint`, `npm run format:check`, `npm test`, `npm run build`
- CI also asks for 90 percent coverage on both sides.
- Run `scripts/hooks/install.sh` once per clone to switch on the git hooks.

## Engine, advice and coach
- The engine is plain C# in `GymRatService.Service/Progression`. No model computes a number.
- Thresholds are named values in a settings type, never numbers inside the logic.
- The coach may create and rename workouts. Every other change is a proposal, and only the user's Apply carries it out.
