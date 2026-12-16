import { useEffect, useState } from 'react'
import type { PartApprovalState } from '../components/ApprovalStatus/approvalUtils'
import { partsApi } from '../data/partsApi'
import type { Part } from '../types/part'

export function usePartApprovals(parts: Part[], revision: number) {
  const [states, setStates] = useState<Record<number, PartApprovalState>>({})
  const ids = parts.map((part) => part.id).join(',')

  useEffect(() => {
    let active = true
    const partIds = ids ? ids.split(',').map(Number) : []
    async function load() {
      setStates({})
      for (let index = 0; index < partIds.length; index += 8) {
        const batch = await Promise.all(
          partIds
            .slice(index, index + 8)
            .map(async (id): Promise<[number, PartApprovalState]> => {
              try {
                const result = await partsApi.currentSubmission(id)
                if (
                  !result ||
                  result.partId !== id ||
                  result.submission === undefined ||
                  (result.submission !== null &&
                    !Array.isArray(result.submission.steps))
                )
                  throw new Error('Invalid approval status')
                return [id, { kind: 'loaded', submission: result.submission }]
              } catch {
                return [id, { kind: 'error' }]
              }
            }),
        )
        if (!active) return
        setStates((previous) => ({ ...previous, ...Object.fromEntries(batch) }))
      }
    }
    void load()
    return () => {
      active = false
    }
  }, [ids, revision])
  return states
}
