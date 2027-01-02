import { isWorkoutPath } from './workoutPath'

const TITLES: Record<string, string> = {
  '/': 'Home',
  '/login': 'Log in',
  '/register': 'Create account',
  '/workouts': 'Workouts',
  '/split': 'Split',
  '/progress': 'Progress',
  '/history': 'Workout history',
  '/exercises': 'Library',
  '/settings': 'Settings',
}

export function pageTitle(pathname: string): string {
  const nested = pathname.startsWith('/exercises/') ? 'Exercise' : isWorkoutPath(pathname) ? 'Workout' : null
  const title = TITLES[pathname] ?? nested
  return title ? `${title} · GymRat` : 'GymRat'
}
