import {
  act,
  fireEvent,
  render,
  renderHook,
  screen,
} from '@testing-library/react'
import type { FormEvent } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { useProductEditor } from './useProductEditor'

function formEvent(): FormEvent<HTMLFormElement> {
  let captured: FormEvent<HTMLFormElement> | undefined
  const view = render(
    <form
      onSubmit={(event) => {
        event.preventDefault()
        captured = event
      }}
    />,
  )
  const form = view.container.querySelector('form')
  if (!form) throw new Error('Test form was not found.')
  fireEvent.submit(form)
  view.unmount()
  if (!captured) throw new Error('Test form did not submit.')
  return captured
}

describe('useProductEditor', () => {
  it('rejects an invalid date without saving', () => {
    const save = vi.fn().mockResolvedValue(true)
    const setError = vi.fn()
    function TestForm() {
      const editor = useProductEditor(save, false, setError)
      return (
        <form aria-label="Product editor" onSubmit={editor.submit}>
          <button
            type="button"
            onClick={() => {
              editor.openCreate()
              editor.setForm({
                name: 'Valve',
                description: 'Description',
                manufacturer: 'Acme',
                designation: 'V1',
                applicationDate: '2025-01-01T00:00:00.000Z',
              })
              editor.setDateInput('invalid')
            }}
          >
            Prepare
          </button>
          <button type="submit">Save</button>
        </form>
      )
    }
    render(<TestForm />)
    fireEvent.click(screen.getByRole('button', { name: 'Prepare' }))
    fireEvent.submit(screen.getByRole('form', { name: 'Product editor' }))
    expect(setError).toHaveBeenLastCalledWith(
      'Please enter a valid application date.',
    )
    expect(save).not.toHaveBeenCalled()
  })

  it('starts only one save for simultaneous submissions and allows a partial-save retry', async () => {
    let finish!: (value: boolean | { savedId: number }) => void
    const pending = new Promise<boolean | { savedId: number }>((resolve) => {
      finish = resolve
    })
    const save = vi
      .fn()
      .mockReturnValueOnce(pending)
      .mockResolvedValueOnce(true)
    const { result } = renderHook(() => useProductEditor(save, false, vi.fn()))
    act(() => {
      result.current.openCreate()
      result.current.setForm({
        name: 'Valve',
        description: '',
        manufacturer: '',
        designation: '',
        applicationDate: '2025-01-01T00:00:00.000Z',
      })
      result.current.setDateInput('2025-01-01T00:00')
    })
    const event = formEvent()
    const preventDefault = vi.spyOn(event, 'preventDefault')
    let first!: Promise<void>
    let second!: Promise<void>
    act(() => {
      first = result.current.submit(event)
      second = result.current.submit(event)
    })
    expect(save).toHaveBeenCalledTimes(1)
    expect(preventDefault).toHaveBeenCalledTimes(2)
    await act(async () => {
      finish({ savedId: 42 })
      await Promise.all([first, second])
    })
    expect(result.current.editor).toEqual({ mode: 'edit', id: 42 })
    await act(async () => result.current.submit(event))
    expect(save).toHaveBeenCalledTimes(2)
    expect(save.mock.calls[1][0]).toEqual({ mode: 'edit', id: 42 })
    expect(result.current.editor).toBeNull()
  })

  it('releases the submission guard after a rejected save', async () => {
    const error = new Error('Save failed')
    const save = vi
      .fn()
      .mockRejectedValueOnce(error)
      .mockResolvedValueOnce(true)
    const { result } = renderHook(() => useProductEditor(save, false, vi.fn()))
    act(() => {
      result.current.openCreate()
      result.current.setForm({
        name: 'Valve',
        description: '',
        manufacturer: '',
        designation: '',
        applicationDate: '2025-01-01T00:00:00.000Z',
      })
      result.current.setDateInput('2025-01-01T00:00')
    })
    const event = formEvent()
    await act(async () => {
      await expect(result.current.submit(event)).rejects.toThrow('Save failed')
    })
    expect(result.current.editor).toEqual({ mode: 'create' })
    await act(async () => result.current.submit(event))
    expect(save).toHaveBeenCalledTimes(2)
    expect(result.current.editor).toBeNull()
  })
})
