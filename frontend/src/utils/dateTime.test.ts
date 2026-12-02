import { describe, expect, it } from 'vitest'
import { localDateTime } from './dateTime'

describe('localDateTime', () => {
  it('formats a date in local time with seconds', () => {
    const local = new Date(2025, 0, 2, 3, 4, 5)
    expect(localDateTime(local.toISOString())).toBe('2025-01-02T03:04:05')
  })

  it('returns an empty string for invalid dates', () => {
    expect(localDateTime('not-a-date')).toBe('')
  })
})
