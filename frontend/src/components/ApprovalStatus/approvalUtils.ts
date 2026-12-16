import type { WorkflowSubmission } from '../../data/partsApi'

export type PartApprovalState =
  { kind: 'loaded'; submission: WorkflowSubmission | null } | { kind: 'error' }

export const steps = [
  { key: 'applied', label: 'Applied' },
  { key: 'technical', label: 'Technical' },
  { key: 'environmental', label: 'Environment' },
] as const

export function stepStatus(
  state: PartApprovalState | undefined,
  key: string,
): string {
  if (!state) return 'Loading'
  if (state.kind === 'error') return 'Unavailable'
  if (!state.submission) return 'Not submitted'
  return (
    state.submission.steps.find((step) => step.key === key)?.status ??
    'Unavailable'
  )
}

export function approvalRank(
  state: PartApprovalState | undefined,
): number | null {
  if (!state || state.kind === 'error') return null
  if (!state.submission) return 1
  const ranks: (number | null)[] = steps.map(({ key }) => {
    const status = stepStatus(state, key)
    return status === 'Stop'
      ? 0
      : status === 'Pending'
        ? 2
        : status === 'Ok'
          ? 3
          : null
  })
  if (ranks.some((rank) => rank === null)) return null
  return Math.min(...ranks.filter((rank): rank is number => rank !== null))
}
