import { describe, expect, it } from 'vitest'
import html from '../../index.html?raw'
import manifest from '../../public/manifest.json'

const publicFiles = Object.keys(import.meta.glob('../../public/*', { query: '?url', eager: false })).map((path) =>
  path.replace('../../public', ''),
)

describe('installed app', () => {
  it('names the app and opens it without browser bars', () => {
    expect(manifest).toMatchObject({ id: '/', name: 'GymRat', short_name: 'GymRat', start_url: '/' })
    expect(manifest.display).toBe('standalone')
  })

  it('has 192, 512 and maskable icons that exist', () => {
    expect(manifest.icons.map((icon) => icon.sizes)).toEqual(['192x192', '512x512', '512x512'])
    expect(manifest.icons.some((icon) => icon.purpose === 'maskable')).toBe(true)
    for (const icon of manifest.icons) {
      expect(publicFiles).toContain(icon.src)
    }
  })

  it('links the manifest, the touch icon and the theme colour', () => {
    expect(html).toContain('rel="manifest" href="/manifest.json"')
    expect(html).toContain('href="/apple-touch-icon.png"')
    expect(html).toContain(`name="theme-color" content="${manifest.theme_color}"`)
    expect(publicFiles).toContain('/apple-touch-icon.png')
  })
})
