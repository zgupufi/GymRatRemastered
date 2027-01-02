# 010: A save carries the list it replaces, and late sets go to the finished workout

Status: accepted. Replaces [005](005-last-write-wins-for-sets.md).

## Context

005 let the last save win. Two devices in the same workout overwrote each other without a word, and a save that the phone had given up on could still arrive later and delete newer sets. The phone also dropped sets when the workout had been ended on another device.

## Decision

- `PUT /api/sessions/{id}/exercises/{exerciseId}/sets` accepts `previousSets`, the list the client believes the server has. If the stored list equals the new list, nothing changes. If it equals `previousSets`, it is replaced. Otherwise the server answers 400 `BLException_SessionsService_SetsChanged`. Without the field it behaves as before.
- `PUT /api/sessions/{id}/exercises/{exerciseId}/corrected-sets` stores a list in a finished session with the same check. It never moves the finish time.
- On `SetsChanged` the app reads the server's list and compares it with its own, in this order: a list it sent itself earlier, or a list that is a start of its own, is sent again on top of the server's list; its own list being a start of the server's list means the other device logged more, so the server's list is taken; anything else is a conflict and the user chooses between "Keep this phone's sets" and "Use the other sets". Two different lists are never joined.
- When the workout was ended on another device, the app sends the unsent sets with `corrected-sets` and says so. Sets of a workout that no longer exists stay on the phone, in a card on the start page, until the user removes them.

- A save changes the stored rows in place by set number: rows that are still in the list are updated, new ones are added, missing ones are removed. A unique index on session, exercise and set number (changeset `027`) refuses doubled rows.
- One lock protects the session: every save, correction and end of a session first does an update of the session row in the same transaction, so two saves of one session run one after the other.

## Consequences

- No set is dropped without the user knowing. The app asks only when it cannot combine the lists itself.
- An old open page that does not send `previousSets` still overwrites, as before.
- Sets of a deleted, empty session need a server endpoint that creates a finished session from the phone's data; until it exists they stay on the phone.
