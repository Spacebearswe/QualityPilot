import { vi } from 'vitest'

export function installCorrectionTestLocks() {
  const pending = new Map<string, Promise<void>>()
  const request = vi.fn(<T>(name: string, callback: () => T): Promise<T> => {
    const result = (pending.get(name) ?? Promise.resolve()).then(callback)
    pending.set(
      name,
      result.then(
        () => undefined,
        () => undefined,
      ),
    )
    return result
  })
  const original = navigator
  vi.stubGlobal(
    'navigator',
    new Proxy(original, {
      get(target, property) {
        if (property === 'locks') return { request }
        return Reflect.get(target, property, target)
      },
    }),
  )
  return request
}
