import { expect, test, type Locator, type Page } from '@playwright/test'

const PASSWORD = 'Smoke-Test-Passw0rd!'
const FIRST_EXERCISE = 'Bench Press'
const SECOND_EXERCISE = 'Incline Dumbbell Press'
const DECIMAL_WEIGHT = '62.5'
const SECOND_WEIGHT = '22.5'

const MIN_TAP_HEIGHT = 43.9

async function expectTapHeight(buttons: Locator) {
  const count = await buttons.count()
  expect(count).toBeGreaterThan(0)
  for (let index = 0; index < count; index += 1) {
    await expect.poll(async () => (await buttons.nth(index).boundingBox())?.height ?? 0).toBeGreaterThanOrEqual(MIN_TAP_HEIGHT)
  }
}

function uniqueEmail(projectName: string): string {
  const suffix = `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`
  return `smoke-${projectName}-${suffix}@example.com`
}

async function goTo(page: Page, name: string) {
  await page.getByRole('link', { name, exact: true }).filter({ visible: true }).first().click()
}

async function addExercise(page: Page, name: string) {
  await page.getByRole('textbox', { name: 'Search exercises' }).fill(name)
  await page.getByRole('button', { name: `Add ${name}`, exact: true }).click()
  await expect(page.getByRole('button', { name: `Remove ${name}`, exact: true })).toBeVisible()
}

async function logSet(page: Page, weight: string, reps: string) {
  await page.getByRole('textbox', { name: 'Set 1 weight' }).fill(weight)
  await page.getByRole('spinbutton', { name: 'Set 1 reps' }).fill(reps)
  const saved = page.waitForResponse(
    (response) => response.url().includes('/exercises/') && response.url().endsWith('/sets') && response.request().method() === 'PUT',
  )
  await page.getByRole('button', { name: /^Log .+ × [0-9]+$/ }).click()
  expect((await saved).ok()).toBe(true)
}

test('register, plan, train, resume and review progress', async ({ page }, testInfo) => {
  const unexpectedDialogs: string[] = []
  page.on('dialog', (dialog) => {
    if (dialog.type() === 'beforeunload') {
      void dialog.accept()
      return
    }
    unexpectedDialogs.push(`${dialog.type()}: ${dialog.message()}`)
    void dialog.dismiss()
  })
  const dayName = new Date().toLocaleDateString('en-US', { weekday: 'long', timeZone: 'UTC' })

  await page.goto('/register')
  await page.getByLabel('First name').fill('Smoke')
  await page.getByLabel('Email').fill(uniqueEmail(testInfo.project.name))
  await page.getByLabel('Password', { exact: true }).fill(PASSWORD)
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  await expect(page).toHaveURL(/\/$/)

  await goTo(page, 'Workouts')
  await page.getByRole('button', { name: 'Create workout' }).click()
  await addExercise(page, FIRST_EXERCISE)
  await addExercise(page, SECOND_EXERCISE)
  for (const name of [FIRST_EXERCISE, SECOND_EXERCISE]) {
    await page.getByRole('spinbutton', { name: `Sets for ${name}` }).fill('1')
  }
  await expect(page.getByRole('status').filter({ hasText: 'Saved' })).toBeVisible()

  await goTo(page, 'Split')
  await page.getByRole('button', { name: `${dayName} workout` }).click()
  await page.getByRole('option').filter({ hasText: 'New workout' }).click()
  await page.getByRole('button', { name: 'Save split' }).click()
  await expect(page.getByText('Split saved')).toBeVisible()

  await goTo(page, 'Home')
  await expect(page.getByRole('list', { name: /Exercises in today/ })).toContainText(FIRST_EXERCISE)
  await page.getByRole('link', { name: 'Start workout' }).click()
  const started = page.waitForResponse(
    (response) => response.url().endsWith('/api/sessions') && response.request().method() === 'POST',
  )
  await page.getByRole('button', { name: 'Start workout' }).click()
  const startResponse = await started
  expect(startResponse.ok()).toBe(true)
  const { id: sessionId } = await startResponse.json() as { id: string }
  await expect(page.getByText('Exercise 1 of 2')).toBeVisible()
  await expect(page.getByRole('heading', { name: FIRST_EXERCISE })).toBeVisible()

  await expectTapHeight(page.getByRole('group', { name: 'Effort for set 1' }).getByRole('button'))
  await expectTapHeight(page.getByRole('button', { name: 'Minimize workout' }))
  await expectTapHeight(page.getByRole('button', { name: 'Rest sound' }))
  await expectTapHeight(page.getByRole('button', { name: 'Add set' }))
  await expectTapHeight(page.getByRole('button', { name: 'Remove last' }))
  await logSet(page, DECIMAL_WEIGHT, '10')
  await expectTapHeight(page.getByRole('timer', { name: 'Rest timer' }).getByRole('button'))
  const roomy = page.viewportSize()
  await page.setViewportSize({ width: 320, height: 640 })
  await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight))
  const dock = await page.locator('.execution__dock').boundingBox()
  const lastRow = await page.getByRole('button', { name: 'Remove last' }).boundingBox()
  expect((lastRow?.y ?? 0) + (lastRow?.height ?? 0)).toBeLessThanOrEqual(dock?.y ?? 0)
  await page.setViewportSize(roomy ?? { width: 412, height: 915 })
  await expect(page.getByText('Exercise 2 of 2')).toBeVisible()
  await expect(page.getByRole('heading', { name: SECOND_EXERCISE })).toBeVisible()
  await logSet(page, SECOND_WEIGHT, '12')

  await page.getByRole('link', { name: SECOND_EXERCISE, exact: true }).click()
  await expect(page.getByRole('heading', { level: 1, name: SECOND_EXERCISE })).toBeVisible()

  const active = page.waitForResponse(
    (response) => response.url().endsWith('/api/sessions/active') && response.request().method() === 'GET',
  )
  await page.goBack()
  const activeResponse = await active
  expect(activeResponse.ok()).toBe(true)
  expect(await activeResponse.json()).toMatchObject({ sessionId })
  await expect(page.getByText('Exercise 2 of 2')).toBeVisible()
  await expect(page.getByRole('textbox', { name: 'Set 1 weight' })).toHaveValue(SECOND_WEIGHT)
  await expect(page.getByRole('spinbutton', { name: 'Set 1 reps' })).toHaveValue('12')
  await expect(page.getByRole('button', { name: 'Undo set 1' })).toBeVisible()

  await page.reload()
  await expect(page.getByText('Exercise 2 of 2')).toBeVisible()
  await expect(page.getByRole('textbox', { name: 'Set 1 weight' })).toHaveValue(SECOND_WEIGHT)
  await expect(page.getByRole('button', { name: 'Undo set 1' })).toBeVisible()
  await page.getByRole('button', { name: 'Previous' }).click()
  await expect(page.getByRole('textbox', { name: 'Set 1 weight' })).toHaveValue(DECIMAL_WEIGHT)

  await page.getByRole('button', { name: 'Minimize workout' }).click()
  const bar = page.getByRole('complementary', { name: 'Workout in progress' })
  await expect(page.getByRole('link', { name: 'Resume workout' })).toBeVisible()
  await expect(page.getByText('2 of 2 sets logged')).toBeVisible()
  await expect(bar).toBeVisible()
  await goTo(page, 'Library')
  await expect(page.getByRole('heading', { level: 1, name: 'Library' })).toBeVisible()
  await bar.getByRole('link').click()
  await expect(page).toHaveURL(new RegExp(`/workout/${sessionId}$`))
  await expect(page.getByText('Exercise 1 of 2')).toBeVisible()
  await expect(bar).toHaveCount(0)
  await page.getByRole('button', { name: 'Next' }).click()

  await page.getByRole('button', { name: 'Finish' }).click()
  await expect(page.getByRole('heading', { name: 'Workout finished' })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Best set per exercise' })).toContainText(`${DECIMAL_WEIGHT} kg × 10`)

  await page.getByRole('link', { name: 'View progress' }).click()
  await page.getByRole('button', { name: FIRST_EXERCISE, exact: true }).click()
  await expect(page.getByText(`${DECIMAL_WEIGHT} kg × 10`)).toBeVisible()

  expect(unexpectedDialogs).toEqual([])
})
