# 004: Weights are stored and sent in kilograms

Status: accepted

## Context

Each user picks kilograms or pounds. History, targets, charts and the coach all compare weights, so they need one unit.

## Decision

Kilograms are the only unit in the database, the API, the coach tools and the CSV export. The frontend converts for display and input in `frontend/src/lib/weight.ts`. Progression targets are calculated in kilograms. The exercise's weight step is stored in kilograms too, but it is chosen and learned in the person's own unit and then kept as the exact kilogram value (see [learned weight steps](../LEARNED_WEIGHT_STEPS.md)). The coach speaks in the user's unit: for a person who uses pounds it reads and passes weights and weight steps in pounds, and the server converts.

## Consequences

- Changing the unit preference never rewrites stored data.
- A screen that shows or reads a weight must go through `weight.ts`.
- Conversions round. `displayWeight` rounds to 0.5 lb or 0.25 kg, and `fromKilograms`, used for volume, rounds to a whole number. For pounds, `toKilograms` prefers a 0.25 kg value that displays as the typed number, and otherwise keeps two decimals. `restoredWeight` refills an input without changing the stored value.
- A step learned in pounds, for example 5 lb, is sent as its exact kilogram value, so targets stay round numbers of pounds. Coach suggestions keep four decimals of the step (changeset `031-2`).
