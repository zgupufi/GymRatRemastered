import { ApiError } from '../../api/client'
import { friendlyErrorMessage } from '../../api/errors'

export function suggestionErrorMessage(error: unknown): string {
  return error instanceof ApiError && error.code && error.status >= 400 && error.status < 500
    ? error.message
    : friendlyErrorMessage(error)
}
