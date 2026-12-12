const queues = new Map<string, Promise<unknown>>()

export function waitForWorkoutSaves(workoutId: string): Promise<unknown> {
  return queues.get(workoutId) ?? Promise.resolve()
}

export function enqueueWorkoutSave<T>(workoutId: string, save: () => Promise<T>): Promise<T> {
  const result = waitForWorkoutSaves(workoutId).then(save)
  queues.set(
    workoutId,
    result.catch(() => undefined),
  )
  return result
}
