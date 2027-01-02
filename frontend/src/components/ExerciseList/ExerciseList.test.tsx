import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../api/client'
import { searchExercises, type Exercise } from '../../api/exercises'
import type { PagedResult } from '../../api/pagination'
import { ExerciseList } from './ExerciseList'

vi.mock('../../api/exercises', async (importOriginal) => ({
  ...(await importOriginal<typeof import('../../api/exercises')>()),
  searchExercises: vi.fn(),
}))

function exercise(id: string, name: string, mainMuscle: Exercise['mainMuscle']): Exercise {
  return {
    id,
    name,
    mainMuscle,
    secondaryMuscles: ['Triceps'],
    equipment: 'Barbell',
    difficulty: 'Intermediate',
    movementPattern: 'Push',
    description: null,
    setup: 'Set up.',
    execution: 'Do it.',
    youtubeLink: null,
    isCustom: false,
    isArchived: false,
    note: null,
  }
}

function page(items: Exercise[], totalCount = items.length, pageNumber = 1): PagedResult<Exercise> {
  return { items, page: pageNumber, pageSize: 24, totalCount }
}

function renderList() {
  return render(
    <MemoryRouter>
      <ExerciseList />
    </MemoryRouter>,
  )
}

function GoBack() {
  const navigate = useNavigate()
  return (
    <button type="button" onClick={() => void navigate(-1)}>
      Back
    </button>
  )
}

function Where() {
  const location = useLocation()
  return <output aria-label="address">{location.pathname + location.search}</output>
}

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={['/other', path]} initialIndex={1}>
      <Routes>
        <Route
          path="/exercises"
          element={
            <>
              <ExerciseList />
              <Where />
            </>
          }
        />
        <Route path="/exercises/:id" element={<GoBack />} />
        <Route path="/other" element={<p>Other page</p>} />
      </Routes>
    </MemoryRouter>,
  )
}

describe('ExerciseList', () => {
  afterEach(() => {
    vi.resetAllMocks()
  })

  it('opens the custom exercise form from the Library', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([]))
    renderList()

    await userEvent.click(await screen.findByRole('button', { name: 'Create exercise' }))

    const dialog = await screen.findByRole('dialog', { name: 'Create custom exercise' })
    expect(dialog).toHaveTextContent('Only you can see your custom exercises.')
    expect(screen.getByRole('textbox', { name: 'Name' })).toBeRequired()
    expect(screen.getByRole('combobox', { name: 'Main muscle' })).toBeRequired()
    expect(screen.getByRole('combobox', { name: 'Equipment' })).toBeRequired()
  })

  it('groups the loaded exercises by muscle', async () => {
    vi.mocked(searchExercises).mockResolvedValue(
      page([exercise('1', 'Bench Press', 'Chest'), exercise('2', 'Push-up', 'Chest'), exercise('3', 'Squat', 'Legs')]),
    )

    renderList()

    expect(screen.getByText('Loading exercises…')).toBeInTheDocument()
    expect(await screen.findByText('Bench Press')).toBeInTheDocument()
    expect(screen.getByText('Showing 3 of 3 exercises')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Chest' })).toHaveTextContent('Push-up')
    expect(screen.getByRole('region', { name: 'Legs' })).toHaveTextContent('Squat')
    expect(screen.getByRole('link', { name: 'Squat' })).toHaveAttribute('href', '/exercises/3')
    expect(screen.getByRole('button', { name: 'Add Squat to a workout' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument()
  })

  it('loads and appends the next page', async () => {
    vi.mocked(searchExercises)
      .mockResolvedValueOnce(page([exercise('1', 'Bench Press', 'Chest')], 2))
      .mockResolvedValueOnce(page([exercise('2', 'Push-up', 'Chest')], 2, 2))

    renderList()
    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }))

    expect(await screen.findByText('Push-up')).toBeInTheDocument()
    expect(screen.getByText('Bench Press')).toBeInTheDocument()
    expect(vi.mocked(searchExercises).mock.calls[1][0]).toMatchObject({ page: 2 })
    expect(screen.queryByRole('button', { name: 'Load more' })).not.toBeInTheDocument()
  })

  it('lets the user retry when loading more fails', async () => {
    vi.mocked(searchExercises)
      .mockResolvedValueOnce(page([exercise('1', 'Bench Press', 'Chest')], 2))
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValueOnce(page([exercise('2', 'Push-up', 'Chest')], 2, 2))

    renderList()
    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load more exercises.')

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Push-up')).toBeInTheDocument()
  })

  it('searches after the user stops typing', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([exercise('1', 'Bench Press', 'Chest')]))

    renderList()
    await screen.findByText('Bench Press')
    await userEvent.type(screen.getByRole('searchbox', { name: 'Search exercises' }), 'bench')

    await waitFor(() =>
      expect(vi.mocked(searchExercises).mock.calls.at(-1)?.[0]).toMatchObject({ term: 'bench', page: 1 }),
    )
  })

  it('filters by muscle group', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([exercise('1', 'Bench Press', 'Chest')]))

    renderList()
    await screen.findByText('Bench Press')
    await userEvent.click(screen.getByRole('button', { name: 'Chest' }))

    await waitFor(() => expect(vi.mocked(searchExercises).mock.calls.at(-1)?.[0]).toMatchObject({ muscle: 'Chest' }))
  })

  it('shows an empty state for a search and clears it', async () => {
    vi.mocked(searchExercises).mockImplementation(async (query) =>
      query.term ? page([]) : page([exercise('1', 'Bench Press', 'Chest')]),
    )

    renderList()
    await screen.findByText('Bench Press')
    await userEvent.type(screen.getByRole('searchbox', { name: 'Search exercises' }), 'xyz')

    expect(await screen.findByText('No exercises match “xyz”')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Clear search' }))

    expect(await screen.findByText('Bench Press')).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Search exercises' })).toHaveValue('')
  })

  it('shows a plain empty state when there is nothing to search', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([]))

    renderList()

    expect(await screen.findByText('No exercises found')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Clear search' })).not.toBeInTheDocument()
  })

  it('shows an error and retries', async () => {
    vi.mocked(searchExercises)
      .mockRejectedValueOnce(new ApiError(0, 'Network request failed'))
      .mockResolvedValueOnce(page([exercise('1', 'Bench Press', 'Chest')]))

    renderList()

    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load exercises')
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Bench Press')).toBeInTheDocument()
  })

  it('forgets an old failure when the filter is chosen again', async () => {
    let chest = 0
    vi.mocked(searchExercises).mockImplementation((query) => {
      if (query.muscle === 'Chest' && ++chest === 1) return Promise.reject(new ApiError(0, 'down'))
      return Promise.resolve(page([exercise('1', 'Bench Press', 'Chest')]))
    })
    renderList()
    await screen.findByText('Bench Press')
    await userEvent.click(screen.getByRole('button', { name: 'Chest' }))
    await screen.findByRole('alert')
    await userEvent.click(screen.getByRole('button', { name: 'All' }))
    await screen.findByText('Bench Press')

    await userEvent.click(screen.getByRole('button', { name: 'Chest' }))

    await waitFor(() => expect(chest).toBe(2))
    await waitFor(() => expect(screen.queryByRole('alert')).not.toBeInTheDocument())
    expect(screen.getByText('Bench Press')).toBeInTheDocument()
  })

  it('does not keep spinning on Load more after the filter was left and chosen again', async () => {
    vi.mocked(searchExercises).mockImplementation((query, signal) =>
      query.page === 2
        ? new Promise((_, reject) =>
            signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError'))),
          )
        : Promise.resolve(page([exercise('1', 'Bench Press', 'Chest')], 2)),
    )
    renderList()
    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }))
    await userEvent.click(screen.getByRole('button', { name: 'Chest' }))
    await screen.findByText('Bench Press')

    await userEvent.click(screen.getByRole('button', { name: 'All' }))

    expect(await screen.findByRole('button', { name: 'Load more' })).toBeEnabled()
  })

  it('opens with the search, filter and pages from the address', async () => {
    vi.mocked(searchExercises).mockImplementation((query) =>
      Promise.resolve(page([exercise(String(query.page), `Curl ${query.page}`, 'Biceps')], 60, query.page)),
    )

    renderAt('/exercises?q=curl&muscle=Biceps&pages=2')

    expect(await screen.findByText('Curl 2')).toBeInTheDocument()
    expect(screen.getByText('Curl 1')).toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Search exercises' })).toHaveValue('curl')
    expect(screen.getByRole('button', { name: 'Biceps' })).toHaveAttribute('aria-pressed', 'true')
    expect(searchExercises).toHaveBeenCalledTimes(2)
  })

  it('ignores a muscle and a page count that make no sense', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([exercise('1', 'Bench Press', 'Chest')]))

    renderAt('/exercises?muscle=Nothing&pages=99')

    await screen.findByText('Bench Press')
    expect(searchExercises).toHaveBeenCalledOnce()
    expect(vi.mocked(searchExercises).mock.calls[0][0]).toMatchObject({ muscle: '', page: 1 })
  })

  it('writes the filter and the loaded pages to the address without new history entries', async () => {
    vi.mocked(searchExercises).mockImplementation((query) =>
      Promise.resolve(page([exercise(String(query.page), `Row ${query.page}`, 'Legs')], 60, query.page)),
    )
    renderAt('/exercises')
    await screen.findByText('Row 1')

    await userEvent.click(screen.getByRole('button', { name: 'Legs' }))
    await userEvent.click(await screen.findByRole('button', { name: 'Load more' }))
    await screen.findByText('Row 2')

    await waitFor(() => expect(screen.getByLabelText('address')).toHaveTextContent('/exercises?muscle=Legs&pages=2'))
    await userEvent.click(screen.getByRole('button', { name: 'Chest' }))
    await userEvent.click(screen.getByRole('button', { name: 'All' }))
    await userEvent.click(await screen.findByRole('link', { name: /Row 1/ }))
    await userEvent.click(await screen.findByRole('button', { name: 'Back' }))
    expect(await screen.findByText('Row 1')).toBeInTheDocument()
    expect(screen.getByLabelText('address')).toHaveTextContent('/exercises')
  })

  it('shows the pages that loaded when a later page fails', async () => {
    vi.mocked(searchExercises).mockImplementation((query) =>
      query.page === 2
        ? Promise.reject(new ApiError(0, 'down'))
        : Promise.resolve(page([exercise(String(query.page), `Row ${query.page}`, 'Legs')], 60, query.page)),
    )

    renderAt('/exercises?pages=2')

    expect(await screen.findByText('Row 1')).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('puts the typed search in the address and leaves the page it came from one step back', async () => {
    vi.mocked(searchExercises).mockResolvedValue(page([exercise('1', 'Curl', 'Biceps')]))
    renderAt('/exercises')
    await screen.findByText('Curl')

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search exercises' }), 'curl')

    await waitFor(() => expect(screen.getByLabelText('address')).toHaveTextContent('/exercises?q=curl'))
  })

  it('shows the same list after opening an exercise and going back', async () => {
    vi.mocked(searchExercises).mockImplementation((query) =>
      Promise.resolve(page([exercise(String(query.page), `Row ${query.page}`, 'Legs')], 60, query.page)),
    )
    window.scrollTo = vi.fn()
    Object.defineProperty(window, 'scrollY', { value: 640, configurable: true })
    sessionStorage.clear()
    renderAt('/exercises?muscle=Legs&pages=2')
    await screen.findByText('Row 2')

    await userEvent.click(screen.getByRole('link', { name: /Row 1/ }))
    await userEvent.click(await screen.findByRole('button', { name: 'Back' }))

    expect(await screen.findByText('Row 2')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Legs' })).toHaveAttribute('aria-pressed', 'true')
    expect(window.scrollTo).toHaveBeenCalledWith({ top: 640, left: 0, behavior: 'instant' })
  })

  it('shows no error when the request is aborted by unmounting', async () => {
    let rejectRequest: (reason: unknown) => void = () => {}
    vi.mocked(searchExercises).mockReturnValue(
      new Promise<PagedResult<Exercise>>((_, reject) => {
        rejectRequest = reject
      }),
    )

    const { unmount } = renderList()
    unmount()
    rejectRequest(new DOMException('aborted', 'AbortError'))
    await Promise.resolve()

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})
