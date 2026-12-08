const logEl = document.getElementById('log')
const log = (m) => { logEl.textContent = new Date().toLocaleTimeString() + ' ' + m + '\n' + logEl.textContent }
log('UA: ' + navigator.userAgent + '\nmediaSession: ' + ('mediaSession' in navigator) + ' standalone: ' + (navigator.standalone === true))
let audio = null
function wav(rate, bits, seconds) {
  const bps = bits / 8, n = rate * seconds, size = n * bps, v = new DataView(new ArrayBuffer(44 + size))
  const t = (o, s) => { for (let i = 0; i < s.length; i++) v.setUint8(o + i, s.charCodeAt(i)) }
  t(0, 'RIFF'); v.setUint32(4, 36 + size, true); t(8, 'WAVE'); t(12, 'fmt '); v.setUint32(16, 16, true)
  v.setUint16(20, 1, true); v.setUint16(22, 1, true); v.setUint32(24, rate, true); v.setUint32(28, rate * bps, true)
  v.setUint16(32, bps, true); v.setUint16(34, bits, true); t(36, 'data'); v.setUint32(40, size, true)
  if (bits === 8) for (let i = 0; i < n; i++) v.setUint8(44 + i, 128)
  return URL.createObjectURL(new Blob([v.buffer], { type: 'audio/wav' }))
}
function stop() {
  if (audio) { audio.pause(); audio.remove(); audio = null }
  navigator.mediaSession.metadata = null
  navigator.mediaSession.playbackState = 'none'
  log('stop')
}
function start(variant) {
  stop()
  const src = { A: () => wav(8000, 8, 10), B: () => wav(44100, 16, 10), C: () => 'silence.wav', D: () => 'dither.wav', E: () => 'dither.wav' }[variant]()
  audio = new Audio(src)
  audio.loop = true
  audio.setAttribute('playsinline', '')
  if (variant === 'E') { audio.controls = true; document.body.appendChild(audio) }
  ;['loadedmetadata', 'playing', 'pause', 'error', 'stalled'].forEach((e) => audio.addEventListener(e, () => log(variant + ' event ' + e + (e === 'error' ? ' code ' + (audio.error && audio.error.code) : '') + ' dur ' + audio.duration)))
  const end = Date.now() + 120000
  const describe = () => {
    navigator.mediaSession.metadata = new MediaMetadata({ title: 'Rest · test ' + variant, artist: 'GymRat · test', album: 'GymRat' })
    navigator.mediaSession.playbackState = 'playing'
    try { navigator.mediaSession.setPositionState({ duration: 120, position: Math.max(0, 120 - (end - Date.now()) / 1000), playbackRate: 1 }) } catch (e) { log('position ' + e) }
  }
  describe()
  audio.play().then(() => { log(variant + ' play() ok'); describe() }, (e) => log(variant + ' play() refuzat: ' + e.name + ' ' + e.message))
  navigator.mediaSession.setActionHandler('pause', stop)
  navigator.mediaSession.setActionHandler('play', () => undefined)
}
document.querySelectorAll('button[data-v]').forEach((b) => b.addEventListener('click', () => start(b.dataset.v)))
document.getElementById('stop').addEventListener('click', stop)
