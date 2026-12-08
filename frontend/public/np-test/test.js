const logEl = document.getElementById('log')
const log = (m) => { logEl.textContent = new Date().toLocaleTimeString() + ' ' + m + '\n' + logEl.textContent }
log('UA: ' + navigator.userAgent + '\nmediaSession: ' + ('mediaSession' in navigator) + ' standalone: ' + (navigator.standalone === true))
let audio = null
let ticker = null
const clock = (s) => Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0')
const canvas = document.createElement('canvas')
canvas.width = 512
canvas.height = 512
function art(text) {
  const c = canvas.getContext('2d')
  c.fillStyle = '#000'
  c.fillRect(0, 0, 512, 512)
  c.fillStyle = '#22c58b'
  c.textAlign = 'center'
  c.textBaseline = 'middle'
  c.font = '700 210px -apple-system, system-ui, sans-serif'
  c.fillText(text, 256, 270)
  return [{ src: canvas.toDataURL('image/png'), sizes: '512x512', type: 'image/png' }]
}
function wav(rate, bits, seconds) {
  const bps = bits / 8, n = rate * seconds, size = n * bps, v = new DataView(new ArrayBuffer(44 + size))
  const t = (o, s) => { for (let i = 0; i < s.length; i++) v.setUint8(o + i, s.charCodeAt(i)) }
  t(0, 'RIFF'); v.setUint32(4, 36 + size, true); t(8, 'WAVE'); t(12, 'fmt '); v.setUint32(16, 16, true)
  v.setUint16(20, 1, true); v.setUint16(22, 1, true); v.setUint32(24, rate, true); v.setUint32(28, rate * bps, true)
  v.setUint16(32, bps, true); v.setUint16(34, bits, true); t(36, 'data'); v.setUint32(40, size, true)
  if (bits === 8) for (let i = 0; i < n; i++) v.setUint8(44 + i, 128)
  return URL.createObjectURL(new Blob([v.buffer], { type: 'audio/wav' }))
}
const artCache = new Map()
function fixedArt(text) {
  if (artCache.has(text)) return artCache.get(text)
  const c = canvas.getContext('2d')
  c.fillStyle = '#000'
  c.fillRect(0, 0, 512, 512)
  c.fillStyle = '#22c58b'
  c.textAlign = 'center'
  c.textBaseline = 'middle'
  c.font = '700 180px -apple-system, system-ui, sans-serif'
  const cells = text.length === 4 ? [96, 196, 300, 410] : [70, 160, 236, 326, 436]
  for (let i = 0; i < text.length; i++) {
    const ch = text[i]
    c.fillText(ch, cells[i], ch === ':' ? 256 : 270)
  }
  const value = [{ src: canvas.toDataURL('image/png'), sizes: '512x512', type: 'image/png' }]
  artCache.set(text, value)
  return value
}
function stop() {
  clearInterval(ticker)
  if (audio) { audio.pause(); audio.remove(); audio = null }
  navigator.mediaSession.metadata = null
  navigator.mediaSession.playbackState = 'none'
  log('stop')
}
function start(variant) {
  stop()
  const src = { A: () => wav(8000, 8, 10), B: () => wav(44100, 16, 10), H: () => wav(8000, 8, 10), C: () => 'silence.wav', D: () => 'dither.wav', E: () => 'dither.wav', F: () => wav(8000, 8, 10), G: () => wav(8000, 8, 10) }[variant]()
  audio = new Audio(src)
  audio.loop = true
  audio.setAttribute('playsinline', '')
  if (variant === 'E') { audio.controls = true; document.body.appendChild(audio) }
  ;['loadedmetadata', 'playing', 'pause', 'error', 'stalled'].forEach((e) => audio.addEventListener(e, () => log(variant + ' event ' + e + (e === 'error' ? ' code ' + (audio.error && audio.error.code) : '') + ' dur ' + audio.duration)))
  const end = Date.now() + 120000
  const describe = () => {
    const left = clock(Math.max(0, Math.ceil((end - Date.now()) / 1000)))
    const live = variant === 'F' || variant === 'G' || variant === 'H'
    const title = live ? left + ' rest left' : 'Rest · test ' + variant
    const meta = { title, artist: 'GymRat · test', album: 'GymRat' }
    if (variant === 'F') meta.artwork = art(left)
    if (variant === 'H') meta.artwork = fixedArt(left)
    navigator.mediaSession.metadata = new MediaMetadata(meta)
    navigator.mediaSession.playbackState = 'playing'
    try { navigator.mediaSession.setPositionState({ duration: 120, position: Math.max(0, 120 - (end - Date.now()) / 1000), playbackRate: 1 }) } catch (e) { log('position ' + e) }
  }
  describe()
  if (variant === 'F' || variant === 'G') ticker = setInterval(describe, 1000)
  if (variant === 'H') {
    let shown = ''
    ticker = setInterval(() => {
      const left = clock(Math.max(0, Math.ceil((end - Date.now()) / 1000)))
      if (left !== shown) {
        shown = left
        describe()
      }
    }, 200)
  }
  audio.play().then(() => { log(variant + ' play() ok'); describe() }, (e) => log(variant + ' play() refuzat: ' + e.name + ' ' + e.message))
  navigator.mediaSession.setActionHandler('pause', stop)
  navigator.mediaSession.setActionHandler('play', () => undefined)
}
document.querySelectorAll('button[data-v]').forEach((b) => b.addEventListener('click', () => start(b.dataset.v)))
document.getElementById('stop').addEventListener('click', stop)
