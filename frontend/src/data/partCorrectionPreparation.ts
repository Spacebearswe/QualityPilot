import type { CorrectionDetails } from './partCorrectionAudit'

export type PartCorrectionPreparation = {
  partId: number
  details: CorrectionDetails
  products: { id: number; name: string }[]
  contentToken: string
  submissionId: string | null
  rowVersion: string | null
}

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function positiveId(value: unknown): value is number {
  return (
    typeof value === 'number' &&
    Number.isInteger(value) &&
    value > 0 &&
    value <= 2147483647
  )
}

function optionalString(value: unknown): value is string | null {
  return value === null || typeof value === 'string'
}

function isDetails(value: unknown): value is CorrectionDetails {
  return (
    record(value) &&
    typeof value.name === 'string' &&
    value.name.trim().length > 0 &&
    value.name.length <= 200 &&
    optionalString(value.description) &&
    optionalString(value.manufacturer) &&
    optionalString(value.designation) &&
    typeof value.applicationDate === 'string' &&
    /^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)?$/.test(
      value.applicationDate,
    ) &&
    !Number.isNaN(Date.parse(value.applicationDate)) &&
    !value.applicationDate.startsWith('0000-')
  )
}

function validSubmission(submissionId: unknown, rowVersion: unknown): boolean {
  if (submissionId === null) return rowVersion === null
  if (
    typeof submissionId !== 'string' ||
    !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
      submissionId,
    ) ||
    submissionId === '00000000-0000-0000-0000-000000000000' ||
    typeof rowVersion !== 'string' ||
    !/^[A-Za-z0-9+/]{11}=$/.test(rowVersion)
  )
    return false
  try {
    const decoded = atob(rowVersion)
    return decoded.length === 8 && btoa(decoded) === rowVersion
  } catch {
    return false
  }
}

export async function getPartCorrectionPreparation(
  partId: number,
  signal?: AbortSignal,
): Promise<PartCorrectionPreparation> {
  if (!positiveId(partId)) throw new Error('A valid part ID is required.')
  const origin = import.meta.env.VITE_API_ORIGIN ?? ''
  const response = await fetch(
    `${origin}/api/corrections/admin/parts/${partId}/preparation`,
    { method: 'GET', cache: 'no-store', signal },
  )
  if (!response.ok)
    throw new Error(
      `Could not load correction preparation (${response.status}).`,
    )
  const result: unknown = await response.json()
  if (!isPreparation(result, partId))
    throw new Error('The correction preparation response is invalid.')
  return result
}

function isPreparation(
  result: unknown,
  partId: number,
): result is PartCorrectionPreparation {
  return (
    record(result) &&
    result.partId === partId &&
    isDetails(result.details) &&
    Array.isArray(result.products) &&
    result.products.every(
      (product: unknown) =>
        record(product) &&
        positiveId(product.id) &&
        typeof product.name === 'string',
    ) &&
    new Set(result.products.map((product) => product.id)).size ===
      result.products.length &&
    typeof result.contentToken === 'string' &&
    /^v1:[A-F0-9]{64}$/.test(result.contentToken) &&
    validSubmission(result.submissionId, result.rowVersion)
  )
}
