import type { ExerciseTarget } from '../api/sessions'

export const loadAdjustment: NonNullable<ExerciseTarget['setAdjustment']> = {
  loadChangeKg: 2.5,
  lighterFromWeightKg: 10,
  earlySetCount: 2,
  triggers: [
    { repsInReserve: 0, lighterUpToReps: 12, heavierFromReps: null, flagsEarlyLimit: true },
    { repsInReserve: 1, lighterUpToReps: 7, heavierFromReps: null, flagsEarlyLimit: false },
    { repsInReserve: 2, lighterUpToReps: 6, heavierFromReps: null, flagsEarlyLimit: false },
    { repsInReserve: 3, lighterUpToReps: 5, heavierFromReps: 8, flagsEarlyLimit: false },
  ],
}
