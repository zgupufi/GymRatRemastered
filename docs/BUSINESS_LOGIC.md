# GymRat Remastered: How the App Works (Business Logic)

This document explains, in plain language, what the app does and which rules it follows. It is written from the point of view of a user and the product, without technical detail. It describes the current behaviour. A pull request that changes a rule changes the sentence here too. The exact rules of the smart targets and the AI coach are in [SMART_TRAINING_PLAN.md](SMART_TRAINING_PLAN.md).

## 1. What the app is

GymRat is a workout tracker. A person builds their own workouts from an exercise library, plans which workout happens on which day of the week, logs every set while training, and the app tells them what weight and reps to aim for next time. An AI coach can answer questions and suggest changes to the plan, but never changes anything important without the user's confirmation.

The main building blocks are:
- **Account**: the person and their settings.
- **Exercise library**: ready-made exercises plus the user's own.
- **Workouts**: named lists of exercises with sets and rep goals.
- **Weekly split**: which workout is planned on which weekday.
- **Training sessions**: one run through a workout, with every set recorded.
- **Targets**: the suggested weight and reps for the next session.
- **Progress**: charts of strength over time.
- **AI coach**: chat assistant with confirmable suggestions.
- **Data export**: the user can take all their data with them.

## 2. Accounts and sign-in

**Signing up.** A person registers with an email, a password, a first name, an optional last name, a preferred weight unit (kilograms or pounds) and a training level.
- The email is not case sensitive and must be unique. Registering twice with the same email is refused.
- The password must be 8 to 128 characters.
- Names can be up to 50 characters, the email up to 100.
- The web app signs the person in right after signing up.

**Signing in.** The person signs in with email and password. If either is wrong the app gives the same generic message, so nobody can find out which emails have accounts.
- After **5 failed attempts within 15 minutes** for an email, further attempts are blocked for a while and the app says how long to wait. A successful sign-in resets the count.
- There are also limits on how many sign-in, sign-up and session-renewal requests one device or one signed-in person can make, to stop automated abuse. One person cannot use up the limit of another.

**Staying signed in.** Sign-in gives a short-lived pass (15 minutes) that is renewed automatically and invisibly in the background. The renewal credential lasts 30 days of use, but every login expires after 90 days at most, after which the person must sign in again.
- If the app detects that an old renewal credential is being used again after a short grace time of 2 minutes (a sign it might have been stolen), it ends that whole login so the person has to sign in again.
- Signing out ends that login only. Signing out is always harmless, even if already signed out.

**Passwords are stored safely.** The app never stores the password itself, only a scrambled form that is protected with a per-user random value and a secret kept by the service. Even someone with a copy of the database cannot read passwords.

**Changing the password.** The person must enter the current password, and the new one must be valid and different. After a change, the person is signed out on every device, this one included, and signs in again with the new password.

**Forgotten password.** The owner of the service creates a one-time link for the person, who then chooses a new password. See [ACCOUNT_RECOVERY.md](ACCOUNT_RECOVERY.md).

**Deleting the account.** Requires the password. It permanently removes the person and all their data: workouts, split, sessions, history, custom exercises and coach suggestions.

Password confirmations (change password, delete account) count toward a limit of their own.

## 3. Settings

Each person can choose:
- **Weight unit**: kilograms or pounds. This only changes how weights are shown and typed. Everything is stored in kilograms behind the scenes, so switching units never loses accuracy.
- **Default rest time** between sets: 30 seconds to 10 minutes (default 90 seconds).
- **Training level**: beginner, intermediate or advanced. The level is asked at sign-up and can be changed in Settings. It sets how fast the app raises weights and how long it waits before calling a plateau.

Split and Settings are saved by themselves when changed.

## 4. Exercise library

**Ready-made exercises.** The app ships with a catalogue available to everyone and read-only. Each has a main muscle group (Back, Biceps, Chest, Core, Legs, Shoulders, Triceps), equipment (Barbell, Bench, Bodyweight, Cable, Dumbbells, Machine), a difficulty and a movement pattern, secondary muscles, and setup and execution instructions in English and Romanian.

**Finding exercises.** The library can be searched by name or muscle, also with common names and spellings, filtered by muscle group, equipment and movement pattern, and sorted by name, muscle or difficulty.

**Custom exercises.** A person can add their own exercises, visible only to them, up to 300 of them.
- Required: a name (up to 100 characters), a main muscle group and equipment. Optional: a note (up to 2000 characters) and a YouTube link.
- The video link must be a normal secure YouTube video link; other sites are refused.
- Two custom exercises cannot have the same name (ignoring case).
- Custom exercises can be edited.
- **Removing** a custom exercise only hides it ("archives" it). It disappears from the library and can't be added to workouts, but workouts that already contain it and past sessions keep working, so history is never lost.
- An archived custom exercise can be restored. If a new exercise gets the name of an archived one, the app refuses the name and offers to restore the archived one.

## 5. Workouts

A workout is a named plan, such as "Push Day", containing an ordered list of exercises. A person can have up to 100 workouts.

**For each exercise in a workout** the person sets:
- **Number of sets** (1 to 20).
- **Rep range**, a minimum and maximum (1 to 30 each, maximum not below minimum). If not chosen, the range is 8 to 12.
- **Target effort**, how many reps should stay in reserve.
- **Weight step**: the smallest jump when the weight goes up. Allowed values are 0.5, 1, 1.25, 2, 2.5 or 5 kg. If nothing is chosen, the app starts from the equipment (for example 2.5 kg for barbells, 2 kg for dumbbells, 5 kg for machines and cables, 1.25 kg for the rest) and then learns the step from the person's own sets, in the unit they use.

**Rules**
- A workout holds up to 50 exercises, and the same exercise can't be listed twice in one workout.
- Exercises are saved as a whole list in order; when the list is edited, an exercise that stays keeps its previous rep range and weight step unless the person changes them.
- Only exercises visible to the person can be added. An archived custom exercise can stay in a workout that already has it but can't be added to others.
- Workouts can be renamed, searched by name and sorted by name or date created.
- **Deleting a workout** removes the plan, its place in the weekly split and any pending coach suggestions for it. Past sessions stay in the history and keep the workout's name. If the person is in the middle of that workout, the session ends and keeps its sets.
- A person only ever sees and edits their own workouts.

## 6. Weekly split

The split is the weekly schedule: seven days, Monday to Sunday, each with at most one workout or a rest day.
- A day can be assigned a workout or cleared at any time.
- The same workout can appear on several days.
- The home page uses the split to show **today's workout**. If today is a rest day it shows the next planned workout. If the person has no planned days, it shows the setup steps and the workouts with a Start button. After today's workout it shows "Done today" with the totals.

## 7. Training sessions

A session is one real-life run through a workout.

**Starting.** The person starts a workout from the home page or the workouts page.
- Only **one session can be open at a time**.
- If the same workout is already open and was started less than **12 hours** ago, the app **resumes** it instead of starting a new one. This protects against reloads, closed tabs and switching devices.
- If a different workout was open, it is closed first. If it had no sets it is simply discarded; if it had sets it is saved as finished.
- A session left open for 12 hours or more, or whose workout was deleted, is closed by the app the next time the person opens it. It ends at the time of its last logged set. If it had no sets it is discarded.

**During the session.** For each exercise the person logs sets with reps, weight and optionally "reps in reserve" (how many more reps they could have done, 0 to 3, where 0 means a maximum effort). Limits: up to 50 sets per exercise, 1 to 1000 reps, weight 0 to 2000 kg.
- Logged sets are kept on the phone until the server has confirmed them, and sent again when the connection is back. Leaving the workout page does not lose them.
- Saving an exercise sends the whole list of its sets together with the list the phone believes the server has. If another device changed that exercise in the meantime, the app combines the lists when it can. When it cannot, the person chooses between the sets of this phone and the other sets. Two different lists are never joined.
- Each saved set remembers the target the app suggested at the time, so history can show what was suggested versus what was actually done.
- Bodyweight exercises can be logged without a weight; an empty weight counts as 0. Assisted exercises count the help as a weight, and less help is progress.
- The person can rate a set's effort (Easy, Good, Hard, Max). The rating can be changed while the session is open and later in History.
- The screen stays on during a workout, and a rest timer keeps running on other pages and ends with a visible "Rest over".

**Finishing.** The person finishes the session and the app records the end time and total duration. If planned sets are still open, the app asks once before finishing. A session with **no logged sets leaves no trace**.
- After finishing, the person can rate how hard the workout was and note joint aches. A rating or an ache can be corrected for 48 hours.
- A duration above 4 hours that nobody corrected is not shown.
- A session is only used for history, targets and charts once it is finished.
- A finished session can still be corrected in History: its sets can be changed, and sets can be added or removed. It can also be deleted.

**History.** The app shows finished sessions and the recent sessions of an exercise.

## 8. Targets: what to lift next time

Before each workout the app shows, for every exercise, a suggested weight and number of reps, with a short reason. The suggestion follows what the person really did in their recent sessions of that exercise, with the reps in reserve they reported, judged against the rep range of today's workout. The person's training level, a plateau, a lighter week, a reactive deload, how ready they feel and joint aches all change the suggestion. In short:

- With no history no weight is suggested.
- The weight goes up by one step (two for some beginners) when the sets reached the top of the rep range, or when the effort was easier than asked and the strength estimate agrees.
- Otherwise the weight stays and the app asks for one more rep.
- After a plateau the app first offers a lighter week, and a deload only when that did not help.
- Bodyweight and assisted exercises follow their own rules.

The target is a suggestion, never forced. Between sets, the app also gives advice for the next set from the set just done. The exact rules, with their numbers, are in [SMART_TRAINING_PLAN.md](SMART_TRAINING_PLAN.md) and [LEARNED_WEIGHT_STEPS.md](LEARNED_WEIGHT_STEPS.md).

## 9. Progress

For any exercise, the person can see strength over time for the last 3 months, 1 year or all time.
- For each training day the chart shows the best set and an **estimated one-rep max**. It takes the reps in reserve into account, and leaves out sets of more than 12 reps, because they say little about maximal strength. Exercises where a person is helped (assisted) show no estimate.
- Days are grouped using the person's own time zone, so a late-night session counts on the right date.
- Only finished sessions count.

## 10. AI coach

A chat assistant that talks about training in short friendly answers. The web app asks for English.

**What it can do**
- Look at the person's workouts, weekly split, exercise history and today's targets, and what the engine found per exercise.
- Search the exercise library.
- **Create and rename workouts directly.**
- **Propose** (never apply by itself): changing an exercise's sets, rep range, weight step or target effort; swapping an exercise for a variant; starting an offered deload; replacing a workout's exercises; deleting a workout.

**Suggestions need confirmation.** A proposal appears as a card with a short explanation, showing before and after. The person can **apply** or **dismiss** it.
- The coach proposes a change by itself only when the engine found a pattern (for example a plateau or frequent failure, or a joint ache that keeps coming back). Otherwise it proposes a change only when the person asked for it. Replacing or deleting a workout always needs the person's request.
- A change to one exercise may move the number of sets by at most one, and must actually change something.
- A new proposal of the same kind for the same workout replaces the older pending one.
- If the workout was edited after the proposal, applying fails and the suggestion expires, so a stale suggestion can't overwrite newer work.
- Suggestions expire after 7 days.
- A deletion card also shows which weekdays use the workout and how many sessions were done with it.
- The coach makes at most 3 proposals per reply, and creates or renames at most 7 workouts per reply.

**Guardrails**
- It only talks about training and politely declines unrelated topics.
- It gives general information, not medical advice, and for pain, injury or similar suggests seeing a professional. It avoids extreme diets and training through injury.
- It never says something was deleted or replaced before the user confirmed.

**Usage limits** (to control cost): at most 5 messages per minute, 100 per day, and a daily allowance of AI usage per person. The whole app also has a daily limit and a limit per minute for calls to the AI service. If a limit is hit, the app says so and the person can try later. If the AI service is down or busy, a backup model is tried automatically and, failing that, the person sees a friendly error.

## 11. Data export

A person can download all their data at any time: profile, workouts, split, custom exercises, every session with all sets (including the suggested targets), the ratings, readiness and joint aches of sessions, deloads, and coach suggestions. There is also a spreadsheet-friendly file with one row per logged set (weights in kg). The spreadsheet file is protected against formulas hidden in text.

## 12. Languages and units

The app messages are available in English and Romanian, including error messages and exercise instructions. The web app currently always asks for English. Weights can be shown in kg or lb, with rounding for readability (to 0.25 kg or 0.5 lb).

## 13. Privacy and safety rules

- Each person can only ever see and change their own data; anything belonging to someone else behaves as if it doesn't exist.
- Passwords are never stored or shown; changing the password ends every login.
- All limits (sign-in attempts, AI usage) exist to protect accounts and keep costs under control.

## 14. Typical journeys

**First use.** Sign up → build workouts from the library → assign them to weekdays → the home page shows today's workout.

**Training day.** Open today's workout → start the session (or resume it) → look at the suggested weight and reps → log each set → finish → the next suggestion reflects how it went.

**Getting advice.** Ask the coach, for example about a plateau → it reads the history and the engine's findings and may propose a change → the person applies or dismisses the card.

## 15. Good to know

- Opening a session and leaving it empty leaves no history entry.
- A session left open for more than 12 hours is treated as abandoned and closed at its last set.
- Weight steps and rep ranges belong to each exercise in each workout, not globally.
- Changing a password signs the person out on every device. The current 15-minute pass keeps working until it expires, plus a tolerance of 30 seconds.
- Most sign-in and request limits are kept in memory, so they reset if the service restarts.
