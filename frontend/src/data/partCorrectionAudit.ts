export type CorrectionDetails = {
  name: string
  description: string | null
  manufacturer: string | null
  designation: string | null
  applicationDate: string
}

export type PartCorrectionAuditEntry = {
  id: string
  submissionId: string | null
  userId: string
  identityProvider: string
  userDetails: string
  occurredAt: string
  reason: string
  before: CorrectionDetails
  after: CorrectionDetails
  productIds: number[]
}

export type PartCorrectionAuditPage = {
  items: PartCorrectionAuditEntry[]
  nextBefore: number | null
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isNonemptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0
}

function isNullableString(value: unknown): value is string | null {
  return value === null || typeof value === 'string'
}

function isDetails(value: unknown): value is CorrectionDetails {
  return (
    isRecord(value) &&
    typeof value.name === 'string' &&
    isNullableString(value.description) &&
    isNullableString(value.manufacturer) &&
    isNullableString(value.designation) &&
    isNonemptyString(value.applicationDate)
  )
}

function isEntry(value: unknown): value is PartCorrectionAuditEntry {
  return (
    isRecord(value) &&
    isNonemptyString(value.id) &&
    (value.submissionId === null || isNonemptyString(value.submissionId)) &&
    isNonemptyString(value.userId) &&
    isNonemptyString(value.identityProvider) &&
    isNonemptyString(value.userDetails) &&
    isNonemptyString(value.occurredAt) &&
    isNonemptyString(value.reason) &&
    isDetails(value.before) &&
    isDetails(value.after) &&
    Array.isArray(value.productIds) &&
    value.productIds.every(
      (id: unknown) =>
        Number.isSafeInteger(id) &&
        typeof id === 'number' &&
        id > 0 &&
        id <= 2147483647,
    ) &&
    new Set(value.productIds).size === value.productIds.length
  )
}

function isCursor(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value > 0
}

export async function getPartCorrectionAudit(
  partId: number,
  before: number | null,
  signal?: AbortSignal,
): Promise<PartCorrectionAuditPage> {
  if (!Number.isSafeInteger(partId) || partId <= 0 || partId > 2147483647)
    throw new Error('A valid part ID is required.')
  if (before !== null && !isCursor(before))
    throw new Error('The correction audit cursor is invalid.')
  const query = before === null ? '' : `?before=${before}`
  const origin = import.meta.env.VITE_API_ORIGIN ?? ''
  const response = await fetch(
    `${origin}/api/corrections/admin/parts/${partId}/audit${query}`,
    { method: 'GET', cache: 'no-store', signal },
  )
  if (!response.ok)
    throw new Error(`Could not load correction audit (${response.status}).`)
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
    throw new Error('The correction audit response is invalid.')
  return { items: page.items, nextBefore: page.nextBefore }
}
