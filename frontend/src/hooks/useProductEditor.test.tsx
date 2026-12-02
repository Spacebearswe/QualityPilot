import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { useProductEditor } from './useProductEditor'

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
})
