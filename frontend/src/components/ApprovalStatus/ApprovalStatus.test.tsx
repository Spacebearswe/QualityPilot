import { render, screen } from '@testing-library/react'
import { expect, it } from 'vitest'
import type { WorkflowSubmission } from '../../data/partsApi'
import { ApprovalStatus } from './ApprovalStatus'

function submission(statuses: string[]): WorkflowSubmission {
  return {
    submissionId: 'submission',
    partId: 1,
    isCurrent: true,
    rowVersion: 'version',
    isPartLocked: false,
    isUsable: false,
    steps: ['applied', 'technical', 'environmental'].map((key, index) => ({
      key,
      name: key,
      status: statuses[index],
      reviewerRoles: ['approver'],
      locksPartWhenApproved: false,
    })),
  }
}

it.each([false, true])(
  'shows colors and the current border as workflow progresses (detailed: %s)',
  (detailed) => {
    const state = (statuses: string[]) => ({
      kind: 'loaded' as const,
      submission: submission(statuses),
    })
    const { rerender } = render(
      <ApprovalStatus
        state={state(['Pending', 'Pending', 'Pending'])}
        detailed={detailed}
      />,
    )
    const applied = () => screen.getByRole('img', { name: /Applied:/ })
    const technical = () => screen.getByRole('img', { name: /Technical:/ })
    const environmental = () =>
      screen.getByRole('img', { name: /Environment:/ })
    expect(applied()).toHaveStyle({
      backgroundColor: '#edc12c',
      borderColor: '#000000',
      borderWidth: '3px',
    })
    expect(applied()).toHaveAttribute('aria-description', 'Current approval')
    expect(technical()).toHaveStyle({
      backgroundColor: '#616161',
      borderStyle: 'none',
    })
    expect(technical()).toHaveAttribute('aria-description', 'Not yet active')
    expect(environmental()).toHaveStyle({ backgroundColor: '#616161' })

    rerender(
      <ApprovalStatus
        state={state(['Ok', 'Stop', 'Pending'])}
        detailed={detailed}
      />,
    )
    expect(applied()).toHaveStyle({
      backgroundColor: '#2e7d32',
      borderStyle: 'none',
    })
    expect(technical()).toHaveStyle({
      backgroundColor: '#d32f2f',
      borderColor: '#000000',
      borderWidth: '3px',
    })
    expect(technical()).toHaveAttribute('aria-description', 'Current approval')
    expect(environmental()).toHaveStyle({ backgroundColor: '#616161' })

    rerender(
      <ApprovalStatus state={state(['Ok', 'Ok', 'Ok'])} detailed={detailed} />,
    )
    for (const step of [applied(), technical(), environmental()]) {
      expect(step).toHaveStyle({
        backgroundColor: '#2e7d32',
        borderStyle: 'none',
      })
      expect(step).not.toHaveAttribute('aria-description')
    }
  },
)

it('does not mark an unsubmitted or unavailable workflow as current', () => {
  const { rerender } = render(
    <ApprovalStatus state={{ kind: 'loaded', submission: null }} detailed />,
  )
  for (const step of screen.getAllByRole('img')) {
    expect(step).toHaveStyle({
      backgroundColor: '#616161',
      borderStyle: 'none',
    })
    expect(step).not.toHaveAttribute('aria-description')
  }
  rerender(<ApprovalStatus state={{ kind: 'error' }} detailed />)
  for (const step of screen.getAllByRole('img')) {
    expect(step).toHaveStyle({
      backgroundColor: '#616161',
      borderStyle: 'none',
    })
    expect(step).not.toHaveAttribute('aria-description')
  }
})
