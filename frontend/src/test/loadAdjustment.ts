import type { ExerciseTarget } from '../api/sessions'

export const loadAdjustment: NonNullable<ExerciseTarget['setAdjustment']> = {
  loadChangeKg: 2.5,
  lighterFromWeightKg: 10,
  earlySetCount: 2,
  targetRepsToFailure: 10,
  maximumFittedRepsToFailure: 12,
  maximumLoadDropFraction: 0.1,
  maximumLoadRaiseFraction: 0.05,
  maximumSessionChangeFraction: 0.15,
  triggers: [
    { repsInReserve: 0, lighterUpToReps: 8, heavierFromReps: 16, flagsEarlyLimit: true },
    { repsInReserve: 1, lighterUpToReps: 7, heavierFromReps: 15, flagsEarlyLimit: false },
    { repsInReserve: 2, lighterUpToReps: 6, heavierFromReps: 14, flagsEarlyLimit: false },
    { repsInReserve: 3, lighterUpToReps: null, heavierFromReps: 9, flagsEarlyLimit: false },
  ],
}
