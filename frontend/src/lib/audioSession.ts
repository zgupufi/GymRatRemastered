type SessionType = 'ambient' | 'playback'

interface AudioSessionLike {
  type: string
}

export function setAudioSessionType(type: SessionType): void {
  const session = (navigator as Navigator & { audioSession?: AudioSessionLike }).audioSession
  if (!session) {
    return
  }
  try {
    session.type = type
  } catch {
    return
  }
}
