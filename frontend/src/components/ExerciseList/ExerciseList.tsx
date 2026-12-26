import { useCallback, useEffect, useRef, useState, type MouseEvent } from 'react'
import { Search } from 'lucide-react'
import { useLocation, useNavigate, useNavigationType, useSearchParams } from 'react-router-dom'
import { friendlyErrorMessage } from '../../api/errors'
import { MUSCLE_GROUPS, searchExercises, type Exercise } from '../../api/exercises'
import type { PagedResult } from '../../api/pagination'
import { AddToWorkoutModal } from '../AddToWorkoutModal/AddToWorkoutModal'
import { CustomExerciseForm } from '../CustomExerciseForm/CustomExerciseForm'
import { ExerciseCard } from '../ExerciseCard/ExerciseCard'
import { Button } from '../ui/Button'
import { Input } from '../ui/Input'
import { Spinner } from '../ui/Spinner'
import './ExerciseList.css'

const PAGE_SIZE = 24
const SEARCH_DELAY_MS = 300
const MAX_PAGES = 20
const SCROLL_KEY = 'exercise-list-scroll:'

function readPages(value: string | null): number {
  const pages = Number(value)
  return value !== null && Number.isInteger(pages) && pages >= 1 && pages <= MAX_PAGES ? pages : 1
}

type Status = 'loading' | 'ready' | 'error'

interface Group {
  muscle: string
  exercises: Exercise[]
}

function groupByMuscle(exercises: Exercise[]): Group[] {
  const groups: Group[] = []
  for (const exercise of exercises) {
    const last = groups[groups.length - 1]
    if (last && last.muscle === exercise.mainMuscle) {
      last.exercises.push(exercise)
    } else {
      groups.push({ muscle: exercise.mainMuscle, exercises: [exercise] })
    }
  }
  return groups
}

interface Loaded {
  key: string
  items: Exercise[]
  total: number
  page: number
}

interface Failure {
  key: string
  message: string
}

interface MoreState {
  key: string
  failed: boolean
}

export function ExerciseList() {
  const navigate = useNavigate()
  const location = useLocation()
  const navigationType = useNavigationType()
  const [params, setParams] = useSearchParams()
  const term = params.get('q') ?? ''
  const requestedMuscle = params.get('muscle') ?? ''
  const muscle = MUSCLE_GROUPS.some((group) => group === requestedMuscle) ? requestedMuscle : ''
  const pagesRef = useRef(1)
  const scrolled = useRef(false)
  const [input, setInput] = useState(term)
  const [reloadKey, setReloadKey] = useState(0)
  const [loaded, setLoaded] = useState<Loaded | null>(null)
  const [failure, setFailure] = useState<Failure | null>(null)
  const [more, setMore] = useState<MoreState | null>(null)
  const [addingId, setAddingId] = useState<string | null>(null)
  const [creating, setCreating] = useState(false)
  const controller = useRef<AbortController | null>(null)

  const queryKey = [term, muscle, reloadKey].join('|')
  const status: Status = failure?.key === queryKey ? 'error' : loaded?.key === queryKey ? 'ready' : 'loading'
  const items = status === 'ready' && loaded ? loaded.items : []
  const total = loaded?.total ?? 0
  const loadingMore = more !== null && more.key === queryKey && !more.failed
  const moreFailed = more !== null && more.key === queryKey && more.failed
  const errorMessage = failure?.message ?? ''

  const requestedPages = readPages(params.get('pages'))
  useEffect(() => {
    pagesRef.current = requestedPages
  }, [requestedPages])

  const updateParams = useCallback(
    (changes: Record<string, string>) => {
      setParams(
        (current) => {
          const next = new URLSearchParams(current)
          for (const [name, value] of Object.entries(changes)) {
            if (value === '' || (name === 'pages' && value === '1')) {
              next.delete(name)
            } else {
              next.set(name, value)
            }
          }
          return next
        },
        { replace: true },
      )
    },
    [setParams],
  )

  useEffect(() => {
    if (input.trim() === term) {
      return
    }
    const timer = setTimeout(() => updateParams({ q: input.trim(), pages: '1' }), SEARCH_DELAY_MS)
    return () => clearTimeout(timer)
  }, [input, term, updateParams])

  useEffect(() => {
    const request = new AbortController()
    controller.current = request
    const pages = pagesRef.current
    Promise.allSettled(
      Array.from({ length: pages }, (_, index) =>
        searchExercises({ term, muscle, sortBy: 'MainMuscle', page: index + 1, pageSize: PAGE_SIZE }, request.signal),
      ),
    )
      .then((outcomes) => {
        const results: PagedResult<Exercise>[] = []
        for (const outcome of outcomes) {
          if (outcome.status === 'rejected') {
            if (results.length === 0) {
              throw outcome.reason
            }
            break
          }
          results.push(outcome.value)
        }
        setLoaded({
          key: queryKey,
          items: results.flatMap((result) => result.items),
          total: results[0].totalCount,
          page: results.length,
        })
      })
      .catch((error: unknown) => {
        if (!request.signal.aborted) {
          setFailure({ key: queryKey, message: friendlyErrorMessage(error) })
        }
      })
    return () => {
      controller.current?.abort()
      setFailure(null)
      setMore(null)
    }
  }, [term, muscle, queryKey])

  const loadMore = useCallback(() => {
    if (!loaded) {
      return
    }
    const request = new AbortController()
    controller.current = request
    setMore({ key: queryKey, failed: false })
    searchExercises({ term, muscle, sortBy: 'MainMuscle', page: loaded.page + 1, pageSize: PAGE_SIZE }, request.signal)
      .then((result) => {
        setLoaded({
          key: queryKey,
          items: [...loaded.items, ...result.items],
          total: result.totalCount,
          page: result.page,
        })
        setMore(null)
        updateParams({ pages: String(result.page) })
      })
      .catch(() => {
        if (!request.signal.aborted) {
          setMore({ key: queryKey, failed: true })
        }
      })
  }, [loaded, term, muscle, queryKey, updateParams])

  const clearSearch = () => {
    setInput('')
    updateParams({ q: '', muscle: '', pages: '1' })
  }

  useEffect(() => {
    if (status !== 'ready' || scrolled.current || navigationType !== 'POP') {
      return
    }
    scrolled.current = true
    const saved = Number(sessionStorage.getItem(SCROLL_KEY + location.key))
    if (saved > 0) {
      window.scrollTo({ top: saved, left: 0, behavior: 'instant' })
    }
  }, [status, navigationType, location.key])

  const rememberPosition = (event: MouseEvent<HTMLElement>) => {
    if (event.target instanceof Element && event.target.closest('a')) {
      sessionStorage.setItem(SCROLL_KEY + location.key, String(window.scrollY))
    }
  }

  const searching = term.trim() !== '' || muscle !== ''
  const groups = groupByMuscle(items)

  return (
    <section className="exercise-list" onClickCapture={rememberPosition}>
      <div className="exercise-list__controls">
        <Input
          type="search"
          aria-label="Search exercises"
          placeholder="Search by name or sub-muscle…"
          icon={<Search size={18} />}
          value={input}
          onChange={(event) => setInput(event.target.value)}
        />
        <Button onClick={() => setCreating(true)}>Create exercise</Button>
      </div>
      {creating ? (
        <CustomExerciseForm
          submitLabel="Create exercise"
          onClose={() => setCreating(false)}
          onSaved={(exercise) => {
            setCreating(false)
            void navigate(`/exercises/${exercise.id}`)
          }}
        />
      ) : null}
      <div className="exercise-list__chips" role="group" aria-label="Muscle group">
        {['', ...MUSCLE_GROUPS].map((group) => (
          <button
            key={group || 'all'}
            type="button"
            className="exercise-list__chip"
            aria-pressed={muscle === group}
            onClick={() => updateParams({ muscle: group, pages: '1' })}
          >
            {group || 'All'}
          </button>
        ))}
      </div>

      {status === 'loading' ? <Spinner label="Loading exercises…" /> : null}

      {status === 'error' ? (
        <div className="exercise-list__state" role="alert">
          <h2>Could not load exercises</h2>
          <p>{errorMessage}</p>
          <Button variant="danger" onClick={() => setReloadKey((key) => key + 1)}>
            Try again
          </Button>
        </div>
      ) : null}

      {status === 'ready' && items.length === 0 ? (
        <div className="exercise-list__state">
          <h2>{term.trim() ? `No exercises match “${term.trim()}”` : 'No exercises found'}</h2>
          {searching ? (
            <Button variant="secondary" onClick={clearSearch}>
              Clear search
            </Button>
          ) : null}
        </div>
      ) : null}

      {status === 'ready' && items.length > 0 ? (
        <>
          <p className="exercise-list__count" aria-live="polite">
            Showing {items.length} of {total} exercises
          </p>
          {groups.map((group) => (
            <section key={group.muscle} className="exercise-list__group" aria-label={group.muscle}>
              {muscle === '' ? (
                <div className="exercise-list__heading">
                  <h2>{group.muscle}</h2>
                  <span aria-hidden="true" />
                </div>
              ) : (
                <h2 className="visually-hidden">{group.muscle}</h2>
              )}
              <div className="exercise-list__grid">
                {group.exercises.map((exercise) => (
                  <ExerciseCard key={exercise.id} exercise={exercise} onAdd={(chosen) => setAddingId(chosen.id)} />
                ))}
              </div>
            </section>
          ))}
          {items.length < total ? (
            <div className="exercise-list__more">
              {moreFailed ? <p role="alert">Could not load more exercises.</p> : null}
              <Button variant="secondary" loading={loadingMore} onClick={loadMore}>
                {moreFailed ? 'Try again' : 'Load more'}
              </Button>
            </div>
          ) : null}
        </>
      ) : null}
      {addingId ? (
        <AddToWorkoutModal
          key={addingId}
          open
          exerciseId={addingId}
          exerciseName={items.find((item) => item.id === addingId)?.name}
          onClose={() => setAddingId(null)}
        />
      ) : null}
    </section>
  )
}
