import { expect, test, type Page } from '@playwright/test'

const PASSWORD = 'Smoke-Test-Passw0rd!'
const EXERCISE = 'Bench Press'

declare global {
  interface Window {
    __policyViolations: string[]
  }
}

test.beforeEach(({}, testInfo) => {
  test.skip(testInfo.project.name !== 'desktop', 'The policy does not depend on the viewport')
})

async function goTo(page: Page, name: string) {
  await page.getByRole('link', { name, exact: true }).filter({ visible: true }).first().click()
}

test('the pages, an exercise and a running rest with the lock-screen timer raise no policy violation', async ({ page }) => {
  await page.addInitScript(() => {
    window.__policyViolations = []
    document.addEventListener('securitypolicyviolation', (event) => {
      window.__policyViolations.push(`${event.violatedDirective} blocked ${event.blockedURI}`)
    })
    localStorage.setItem('gymrat.restNowPlaying', 'on')
  })
  const dayName = new Date().toLocaleDateString('en-US', { weekday: 'long', timeZone: 'UTC' })

  await page.goto('/register')
  await page.getByLabel('First name').fill('Policy')
  await page.getByLabel('Email').fill(`policy-${Date.now()}-${Math.random().toString(36).slice(2, 8)}@example.com`)
  await page.getByLabel('Password', { exact: true }).fill(PASSWORD)
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()

  await goTo(page, 'Workouts')
  await page.getByRole('button', { name: 'Create workout' }).click()
  await page.getByRole('textbox', { name: 'Search exercises' }).fill(EXERCISE)
  await page.getByRole('button', { name: `Add ${EXERCISE}`, exact: true }).click()
  await expect(page.getByRole('button', { name: `Remove ${EXERCISE}`, exact: true })).toBeVisible()
  await page.getByRole('spinbutton', { name: `Sets for ${EXERCISE}` }).fill('2')
  await expect(page.getByRole('status').filter({ hasText: 'Saved' })).toBeVisible()

  await goTo(page, 'Split')
  await page.getByRole('button', { name: `${dayName} workout` }).click()
  await page.getByRole('option').filter({ hasText: 'New workout' }).click()
  await page.getByRole('button', { name: 'Save split' }).click()
  await expect(page.getByText('Split saved')).toBeVisible()

  await goTo(page, 'Home')
  await page.getByRole('link', { name: 'Start workout' }).click()
  await page.getByRole('button', { name: 'Start workout' }).click()
  await expect(page.getByRole('heading', { name: EXERCISE })).toBeVisible()
  await page.getByRole('textbox', { name: 'Set 1 weight' }).fill('60')
  await page.getByRole('spinbutton', { name: 'Set 1 reps' }).fill('10')
  await page.getByRole('button', { name: /^Log .+ × [0-9]+$/ }).click()
  await page.waitForTimeout(2000)

  await page.getByRole('link', { name: EXERCISE, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: EXERCISE })).toBeVisible()
  await page.waitForTimeout(500)

  expect(await page.evaluate(() => window.__policyViolations)).toEqual([])
})
