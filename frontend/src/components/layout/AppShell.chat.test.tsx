import { act, render, screen } from '@testing-library/react'
import userEvent, { type UserEvent } from '@testing-library/user-event'
import { Link, MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { setAccessToken } from '../../api/client'
import { AuthProvider } from '../../auth/AuthProvider'
import { useAuth } from '../../auth/AuthContext'
import { AppShell } from './AppShell'

let account = 'ana'
let replies: ((response: Response) => void)[] = []

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status })
const reply = (text: string) => json({ reply: text, workoutsChanged: false, suggestions: [] })

async function server(url: string, init?: RequestInit): Promise<Response> {
  if (url.endsWith('/api/chat/messages')) {
    return new Promise((resolve) => replies.push(resolve))
  }
  if (url.endsWith('/api/auth/login')) {
    account = (JSON.parse(init?.body as string) as { email: string }).email
    return json({ accessToken: account })
  }
  if (url.endsWith('/api/auth/refresh')) {
    return json({ accessToken: account })
  }
  if (url.endsWith('/api/users/me')) {
    return json({ id: account, firstName: account, email: account, weightUnit: 0, defaultRestTimeSeconds: 90 })
  }
  return json({ items: [], page: 1, pageSize: 100, totalCount: 0 })
}

function Page() {
  const { status, login, logout } = useAuth()
  return (
    <main>
      <p>{status}</p>
      <button onClick={() => void login('ana', 'x')}>Log in as Ana</button>
      <button onClick={() => void login('bogdan', 'x')}>Log in as Bogdan</button>
      <button onClick={logout}>Log out</button>
      <Link to="/settings">Go to settings</Link>
      <Link to="/">Go home</Link>
    </main>
  )
}

function renderApp() {
  window.scrollTo = vi.fn()
  render(
    <MemoryRouter>
      <AuthProvider>
        <Routes>
          <Route element={<AppShell />}>
            <Route path="*" element={<Page />} />
          </Route>
        </Routes>
      </AuthProvider>
    </MemoryRouter>,
  )
  return userEvent.setup()
}

async function openCoach(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: 'Open GymRat Coach' }, { timeout: 5000 }))
}

async function say(user: UserEvent, text: string) {
  await user.type(screen.getByLabelText('Message the coach'), `${text}{Enter}`)
}

async function land(index: number, response: Response) {
  await act(async () => {
    replies[index](response)
    await new Promise((done) => setTimeout(done, 20))
  })
}

describe('coach chat across users and pages', () => {
  beforeEach(() => {
    replies = []
    vi.stubGlobal('fetch', vi.fn(server))
  })

  afterEach(() => {
    setAccessToken(null)
    sessionStorage.clear()
    localStorage.clear()
    vi.unstubAllGlobals()
  })

  it('drops a reply that lands after logout', async () => {
    const user = renderApp()
    await user.click(screen.getByRole('button', { name: 'Log in as Ana' }))
    await openCoach(user)
    await say(user, 'My left elbow aches')
    await user.click(screen.getByRole('button', { name: 'Log out' }))
    await screen.findByText('anonymous')

    await land(0, reply('Rest it, Ana'))
    await user.click(screen.getByRole('button', { name: 'Log in as Bogdan' }))
    await openCoach(user)

    expect(screen.queryByText('My left elbow aches')).not.toBeInTheDocument()
  })

  it.each([
    ['the old format', '[{"id":0,"kind":"user","content":"My left elbow aches"}]'],
    ['another owner', '{"owner":"ana","entries":[{"id":0,"kind":"user","content":"My left elbow aches"}]}'],
  ])('does not show the chat of %s after a reload', async (_name, stored) => {
    sessionStorage.setItem('gymrat_chat_history', stored)
    localStorage.setItem('gymrat.signedIn', '1')
    account = 'bogdan'
    const user = renderApp()
    await openCoach(user)

    expect(screen.queryByText('My left elbow aches')).not.toBeInTheDocument()
  })

  it('keeps one request running while the user visits Settings', async () => {
    const user = renderApp()
    await user.click(screen.getByRole('button', { name: 'Log in as Ana' }))
    await openCoach(user)
    await say(user, 'First question')
    await user.click(screen.getByRole('link', { name: 'Go to settings' }))
    await user.click(screen.getByRole('link', { name: 'Go home' }))
    await openCoach(user)

    expect(screen.getByRole('status', { name: 'The coach is typing' })).toBeInTheDocument()
    await land(0, reply('First answer'))
    expect(screen.getByText('First answer')).toBeInTheDocument()
  })

  it('keeps later messages when an old error is retried', async () => {
    const user = renderApp()
    await user.click(screen.getByRole('button', { name: 'Log in as Ana' }))
    await openCoach(user)
    await say(user, 'First question')
    await land(0, json({ code: 'BLException_ChatService_ProviderBusy', message: 'busy' }, 400))
    await say(user, 'Second question')
    await land(1, reply('Second answer'))

    await user.click(screen.getByRole('button', { name: 'Retry' }))
    await land(2, reply('First answer'))

    expect(screen.getByText('Second answer')).toBeInTheDocument()
  })
})
