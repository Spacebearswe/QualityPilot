import type { CorrectionDetails } from './partCorrectionAudit'

export type PartCorrectionCopyAuditEntry = {
  id: string
  sourcePartId: number
  productId: number
  copyPartId: number
  userId: string
  identityProvider: string
  userDetails: string
  occurredAt: string
  reason: string
  before: CorrectionDetails
  after: CorrectionDetails
  sourceProductIds: number[]
}

export type PartCorrectionCopyAuditPage = {
  items: PartCorrectionCopyAuditEntry[]
  nextBefore: number | null
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isNonemptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0
}

function isDetails(value: unknown): value is CorrectionDetails {
  return (
    isRecord(value) &&
    typeof value.name === 'string' &&
    (value.description === null || typeof value.description === 'string') &&
    (value.manufacturer === null || typeof value.manufacturer === 'string') &&
    (value.designation === null || typeof value.designation === 'string') &&
    isNonemptyString(value.applicationDate)
  )
}

function isPositiveId(value: unknown): value is number {
  return (
    typeof value === 'number' &&
    Number.isSafeInteger(value) &&
    value > 0 &&
    value <= 2147483647
  )
}

function isEntry(value: unknown): value is PartCorrectionCopyAuditEntry {
  return (
    isRecord(value) &&
    isNonemptyString(value.id) &&
    isPositiveId(value.sourcePartId) &&
    isPositiveId(value.productId) &&
    isPositiveId(value.copyPartId) &&
    isNonemptyString(value.userId) &&
    isNonemptyString(value.identityProvider) &&
    isNonemptyString(value.userDetails) &&
    isNonemptyString(value.occurredAt) &&
    isNonemptyString(value.reason) &&
    isDetails(value.before) &&
    isDetails(value.after) &&
    Array.isArray(value.sourceProductIds) &&
    value.sourceProductIds.every(isPositiveId) &&
    new Set(value.sourceProductIds).size === value.sourceProductIds.length
  )
}

function isCursor(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value > 0
}

export async function getPartCorrectionCopyAudit(
  sourcePartId: number,
  before: number | null,
  signal?: AbortSignal,
): Promise<PartCorrectionCopyAuditPage> {
  if (!isPositiveId(sourcePartId))
    throw new Error('A valid source part ID is required.')
  if (before !== null && !isCursor(before))
    throw new Error('The copy audit cursor is invalid.')
  const query = before === null ? '' : `?before=${before}`
  const origin = import.meta.env.VITE_API_ORIGIN ?? ''
  const response = await fetch(
    `${origin}/api/corrections/admin/parts/${sourcePartId}/copies/audit${query}`,
    { method: 'GET', cache: 'no-store', signal },
  )
  if (!response.ok)
    throw new Error(
      `Could not load copy correction audit (${response.status}).`,
    )
  const page: unknown = await response.json()
  if (
    !isRecord(page) ||
    !Array.isArray(page.items) ||
    page.items.length > 50 ||
    !page.items.every(isEntry) ||
    new Set(page.items.map((item) => item.id)).size !== page.items.length ||
    !(page.nextBefore === null || isCursor(page.nextBefore)) ||
    (page.nextBefore !== null && page.items.length !== 50) ||
    (before !== null && page.nextBefore !== null && page.nextBefore >= before)
  )
    throw new Error('The copy correction audit response is invalid.')
  return { items: page.items, nextBefore: page.nextBefore }
}
