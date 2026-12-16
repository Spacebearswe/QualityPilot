import type { Part, PartDetails } from '../types/part'
import type { UploadOwner } from './uploadRecovery'

export type PartCreationIntent = {
  version: 1
  requestId: string
  productId: number
  owner: UploadOwner
  details: PartDetails
}

export type PartCreationResult = {
  productId: number
  requestId: string
  status: 'Completed' | 'Cancelled'
  part: Part | null
}

const prefix = 'qualitypilot.part-creation-intent.v1.'
const apiOrigin = import.meta.env.VITE_API_ORIGIN ?? ''
const guidPattern =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/
const emptyGuid = '00000000-0000-0000-0000-000000000000'

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isId(value: unknown): value is number {
  return (
    typeof value === 'number' &&
    Number.isSafeInteger(value) &&
    value > 0 &&
    value <= 2147483647
  )
}

function isOwner(value: unknown): value is UploadOwner {
  return (
    isRecord(value) &&
    typeof value.userId === 'string' &&
    value.userId.trim().length > 0 &&
    value.userId.length <= 200 &&
    typeof value.identityProvider === 'string' &&
    value.identityProvider.trim().length > 0 &&
    value.identityProvider.length <= 100
  )
}

function sameOwner(left: UploadOwner, right: UploadOwner): boolean {
  return (
    left.userId === right.userId &&
    left.identityProvider === right.identityProvider
  )
}

function isDetails(value: unknown): value is PartDetails {
  return (
    isRecord(value) &&
    Object.keys(value).length === 5 &&
    typeof value.name === 'string' &&
    value.name.trim().length > 0 &&
    value.name.length <= 200 &&
    typeof value.description === 'string' &&
    typeof value.manufacturer === 'string' &&
    typeof value.designation === 'string' &&
    typeof value.applicationDate === 'string' &&
    /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$/.test(
      value.applicationDate,
    ) &&
    !value.applicationDate.startsWith('0000-') &&
    !Number.isNaN(Date.parse(value.applicationDate)) &&
    new Date(value.applicationDate).toISOString() === value.applicationDate
  )
}

function isIntent(value: unknown): value is PartCreationIntent {
  return (
    isRecord(value) &&
    value.version === 1 &&
    typeof value.requestId === 'string' &&
    guidPattern.test(value.requestId) &&
    value.requestId !== emptyGuid &&
    isId(value.productId) &&
    isOwner(value.owner) &&
    isDetails(value.details)
  )
}

function readIntent(storage: Storage, key: string): PartCreationIntent {
  const raw = storage.getItem(key)
  if (raw === null) throw new Error('The creation recovery record disappeared.')
  let value: unknown
  try {
    value = JSON.parse(raw)
  } catch {
    throw new Error(
      'Invalid creation recovery record. Do not start another create.',
    )
  }
  if (!isIntent(value) || key !== prefix + value.requestId)
    throw new Error(
      'Invalid creation recovery record. Do not start another create.',
    )
  return value
}

function sameDetails(left: PartDetails, right: PartDetails): boolean {
  return (
    left.name === right.name &&
    left.description === right.description &&
    left.manufacturer === right.manufacturer &&
    left.designation === right.designation &&
    left.applicationDate === right.applicationDate
  )
}

function requireStored(
  storage: Storage,
  owner: UploadOwner,
  intent: PartCreationIntent,
): PartCreationIntent {
  if (!isOwner(owner) || !isIntent(intent) || !sameOwner(intent.owner, owner))
    throw new Error('The creation request does not belong to the current user.')
  const stored = readIntent(storage, prefix + intent.requestId)
  if (
    !sameOwner(stored.owner, owner) ||
    stored.productId !== intent.productId ||
    !sameDetails(stored.details, intent.details)
  )
    throw new Error(
      'The creation recovery record does not match. Do not start another create.',
    )
  return stored
}

export function listPartCreationIntents(
  storage: Storage,
  owner: UploadOwner,
): PartCreationIntent[] {
  if (!isOwner(owner))
    throw new Error(
      'A complete user identity is required for creation recovery.',
    )
  const intents: PartCreationIntent[] = []
  for (let index = 0; index < storage.length; index++) {
    const key = storage.key(index)
    if (key?.startsWith(prefix)) {
      const intent = readIntent(storage, key)
      if (sameOwner(intent.owner, owner)) intents.push(intent)
    }
  }
  return intents
}

export function preparePartCreation(
  storage: Storage,
  owner: UploadOwner,
  productId: number,
  details: PartDetails,
): PartCreationIntent {
  if (!isOwner(owner) || !isId(productId) || !isDetails(details))
    throw new Error('Invalid part creation intent.')
  if (
    listPartCreationIntents(storage, owner).some(
      (item) => item.productId === productId,
    )
  )
    throw new Error(
      'Review the existing creation recovery record before creating another part for this product.',
    )
  const intent: PartCreationIntent = {
    version: 1,
    requestId: crypto.randomUUID().toLowerCase(),
    productId,
    owner: { userId: owner.userId, identityProvider: owner.identityProvider },
    details: {
      name: details.name,
      description: details.description,
      manufacturer: details.manufacturer,
      designation: details.designation,
      applicationDate: details.applicationDate,
    },
  }
  if (!isIntent(intent)) throw new Error('Invalid part creation intent.')
  const body = JSON.stringify(intent.details)
  if (new TextEncoder().encode(body).length > 65536)
    throw new Error('Part creation details exceed the request size limit.')
  const key = prefix + intent.requestId
  if (storage.getItem(key) !== null)
    throw new Error('Creation identifier already exists.')
  try {
    storage.setItem(key, JSON.stringify(intent))
    requireStored(storage, owner, intent)
  } catch (error) {
    throw new Error(
      'Creation recovery storage could not be verified. A record may exist; review storage before starting another create.',
      { cause: error },
    )
  }
  return intent
}

function parseResult(
  value: unknown,
  intent: PartCreationIntent,
): PartCreationResult {
  if (
    !isRecord(value) ||
    value.productId !== intent.productId ||
    typeof value.requestId !== 'string' ||
    value.requestId.toLowerCase() !== intent.requestId ||
    (value.status !== 'Completed' && value.status !== 'Cancelled')
  )
    throw new Error('Invalid creation response. The outcome is uncertain.')
  if (value.status === 'Cancelled') {
    if (value.part !== null)
      throw new Error('Invalid creation response. The outcome is uncertain.')
    return {
      productId: intent.productId,
      requestId: intent.requestId,
      status: 'Cancelled',
      part: null,
    }
  }
  const part = value.part
  if (
    !isRecord(part) ||
    !isId(part.id) ||
    typeof part.name !== 'string' ||
    typeof part.description !== 'string' ||
    typeof part.manufacturer !== 'string' ||
    typeof part.designation !== 'string' ||
    typeof part.applicationDate !== 'string'
  )
    throw new Error('Invalid creation response. The outcome is uncertain.')
  return {
    productId: intent.productId,
    requestId: intent.requestId,
    status: 'Completed',
    part: {
      id: part.id,
      name: part.name,
      description: part.description,
      manufacturer: part.manufacturer,
      designation: part.designation,
      applicationDate: part.applicationDate,
    },
  }
}

async function call(
  intent: PartCreationIntent,
  operation: 'status' | 'create' | 'cancel',
): Promise<PartCreationResult> {
  const path = `/api/workflow/products/${intent.productId}/part-creations/${intent.requestId}${operation === 'cancel' ? '/cancel' : ''}`
  const response = await fetch(`${apiOrigin}${path}`, {
    method:
      operation === 'status' ? 'GET' : operation === 'create' ? 'PUT' : 'POST',
    cache: 'no-store',
    ...(operation === 'status'
      ? {}
      : {
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(intent.details),
        }),
  })
  if (!response.ok) {
    if (operation === 'status' && response.status === 404)
      throw new Error(
        'Creation request not found (404). A delayed request may still arrive; status alone does not cancel it.',
      )
    throw new Error(
      `Creation ${operation} failed (${response.status}); retain the record and review the outcome.`,
    )
  }
  return parseResult(await response.json(), intent)
}

export async function getPartCreationStatus(
  storage: Storage,
  owner: UploadOwner,
  intent: PartCreationIntent,
): Promise<PartCreationResult> {
  return call(requireStored(storage, owner, intent), 'status')
}

export async function retryPartCreation(
  storage: Storage,
  owner: UploadOwner,
  intent: PartCreationIntent,
): Promise<PartCreationResult> {
  return call(requireStored(storage, owner, intent), 'create')
}

export async function cancelPartCreation(
  storage: Storage,
  owner: UploadOwner,
  intent: PartCreationIntent,
): Promise<PartCreationResult> {
  return call(requireStored(storage, owner, intent), 'cancel')
}

export async function acknowledgePartCreation(
  storage: Storage,
  owner: UploadOwner,
  intent: PartCreationIntent,
  expected: PartCreationResult,
): Promise<void> {
  const current = await getPartCreationStatus(storage, owner, intent)
  if (
    current.status !== expected.status ||
    current.part?.id !== expected.part?.id ||
    current.productId !== expected.productId ||
    current.requestId !== expected.requestId
  )
    throw new Error(
      'The creation result changed. Review it before acknowledging.',
    )
  requireStored(storage, owner, intent)
  const key = prefix + intent.requestId
  storage.removeItem(key)
  if (storage.getItem(key) !== null)
    throw new Error('The creation recovery record could not be removed.')
}
