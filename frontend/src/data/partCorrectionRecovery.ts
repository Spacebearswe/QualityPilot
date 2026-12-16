import type { CorrectionDetails } from './partCorrectionAudit'

export type CorrectionOwner = {
  userId: string
  identityProvider: string
  userDetails: string
}

export type CorrectionRequest = {
  details: CorrectionDetails
  expectedContentToken: string
  expectedSubmissionId: string | null
  expectedRowVersion: string | null
  expectedProductIds: number[]
  reason: string
  acknowledgeUnreviewedDetails: true
}

type PartCorrectionIntentBase = {
  version: 1
  operationId: string
  partId: number
  owner: CorrectionOwner
  body: string
}

export type PartCorrectionIntent =
  | (PartCorrectionIntentBase & { kind?: undefined; productId?: undefined })
  | (PartCorrectionIntentBase & { kind: 'copy'; productId: number })

export type CorrectionOutcome = 'committed' | 'cancelled'

const prefix = 'qualitypilot.part-correction-intent.v1.'
const recoveryChangedEvent = 'qualitypilot:part-correction-recovery-changed'

export function partCorrectionRecoveryAvailable(
  owner: CorrectionOwner | null | undefined,
): boolean {
  if (!owner || !validOwner(owner) || typeof window === 'undefined')
    return false
  try {
    return (
      window.localStorage !== null &&
      typeof navigator.locks?.request === 'function'
    )
  } catch {
    return false
  }
}
const coordinationLock = 'qualitypilot.part-correction-intents.v1'
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/
const emptyGuid = '00000000-0000-0000-0000-000000000000'

function withIntentLock<T>(storage: Storage, action: () => T): Promise<T> {
  if (storage !== window.localStorage)
    throw new Error(
      'Correction recovery requires shared local browser storage.',
    )
  if (!navigator.locks || typeof navigator.locks.request !== 'function')
    throw new Error(
      'Browser lock support is required to safely modify correction recovery records.',
    )
  return navigator.locks.request(coordinationLock, action)
}

function record(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function keys(value: Record<string, unknown>, expected: string[]): boolean {
  return (
    Object.keys(value).length === expected.length &&
    expected.every((key) => Object.hasOwn(value, key))
  )
}

function id(value: unknown): value is number {
  return (
    typeof value === 'number' &&
    Number.isSafeInteger(value) &&
    value > 0 &&
    value <= 2147483647
  )
}

function validGuid(value: unknown): value is string {
  return typeof value === 'string' && guid.test(value) && value !== emptyGuid
}

function validOwner(value: unknown): value is CorrectionOwner {
  return (
    record(value) &&
    keys(value, ['userId', 'identityProvider', 'userDetails']) &&
    typeof value.userId === 'string' &&
    value.userId.trim().length > 0 &&
    value.userId.length <= 200 &&
    typeof value.identityProvider === 'string' &&
    value.identityProvider.trim().length > 0 &&
    value.identityProvider.length <= 100 &&
    typeof value.userDetails === 'string' &&
    value.userDetails.trim().length > 0 &&
    value.userDetails.length <= 200
  )
}

function sameOwner(left: CorrectionOwner, right: CorrectionOwner): boolean {
  return (
    left.userId === right.userId &&
    left.identityProvider === right.identityProvider &&
    left.userDetails === right.userDetails
  )
}

function nullableString(value: unknown): boolean {
  return value === null || typeof value === 'string'
}

function validBody(value: unknown): value is CorrectionRequest {
  if (
    !record(value) ||
    !keys(value, [
      'details',
      'expectedContentToken',
      'expectedSubmissionId',
      'expectedRowVersion',
      'expectedProductIds',
      'reason',
      'acknowledgeUnreviewedDetails',
    ])
  )
    return false
  const details = value.details
  if (
    !record(details) ||
    !keys(details, [
      'name',
      'description',
      'manufacturer',
      'designation',
      'applicationDate',
    ]) ||
    typeof details.name !== 'string' ||
    !details.name.trim() ||
    details.name.length > 200 ||
    !nullableString(details.description) ||
    !nullableString(details.manufacturer) ||
    !nullableString(details.designation) ||
    typeof details.applicationDate !== 'string' ||
    !/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|[+-]\d\d:\d\d)?$/.test(
      details.applicationDate,
    ) ||
    Number.isNaN(Date.parse(details.applicationDate)) ||
    details.applicationDate.startsWith('0000-')
  )
    return false
  if (
    typeof value.expectedContentToken !== 'string' ||
    !/^v1:[A-F0-9]{64}$/.test(value.expectedContentToken)
  )
    return false
  if (
    value.expectedSubmissionId === null
      ? value.expectedRowVersion !== null
      : !validGuid(value.expectedSubmissionId) ||
        typeof value.expectedRowVersion !== 'string' ||
        !/^[A-Za-z0-9+/]{11}=$/.test(value.expectedRowVersion)
  )
    return false
  return (
    Array.isArray(value.expectedProductIds) &&
    value.expectedProductIds.every(id) &&
    new Set(value.expectedProductIds).size ===
      value.expectedProductIds.length &&
    typeof value.reason === 'string' &&
    value.reason.trim().length > 0 &&
    value.reason.length <= 2000 &&
    value.acknowledgeUnreviewedDetails === true
  )
}

function parseBody(body: string): CorrectionRequest {
  let value: unknown
  try {
    value = JSON.parse(body)
  } catch {
    throw new Error('Invalid correction recovery record.')
  }
  if (!validBody(value) || JSON.stringify(value) !== body)
    throw new Error('Invalid correction recovery record.')
  return value
}

function validIntent(value: unknown): value is PartCorrectionIntent {
  if (!record(value)) return false
  const isCopy = value.kind === 'copy'
  if (
    !keys(
      value,
      isCopy
        ? [
            'version',
            'operationId',
            'partId',
            'owner',
            'body',
            'kind',
            'productId',
          ]
        : ['version', 'operationId', 'partId', 'owner', 'body'],
    ) ||
    (isCopy && !id(value.productId)) ||
    value.version !== 1 ||
    !validGuid(value.operationId) ||
    !id(value.partId) ||
    !validOwner(value.owner) ||
    typeof value.body !== 'string' ||
    new TextEncoder().encode(value.body).length > 65536
  )
    return false
  try {
    const request = parseBody(value.body)
    return (
      !isCopy ||
      (id(value.productId) &&
        request.expectedProductIds.includes(value.productId))
    )
  } catch {
    return false
  }
}

function readIntent(storage: Storage, key: string): PartCorrectionIntent {
  const raw = storage.getItem(key)
  if (raw === null) throw new Error('Correction recovery record disappeared.')
  let value: unknown
  try {
    value = JSON.parse(raw)
  } catch {
    throw new Error('Invalid correction recovery record.')
  }
  if (!validIntent(value) || key !== prefix + value.operationId)
    throw new Error('Invalid correction recovery record.')
  return value
}

function requireStored(
  storage: Storage,
  owner: CorrectionOwner,
  intent: PartCorrectionIntent,
): PartCorrectionIntent {
  if (
    !validOwner(owner) ||
    !validIntent(intent) ||
    !sameOwner(owner, intent.owner)
  )
    throw new Error(
      'Correction recovery identity does not match the current user.',
    )
  const stored = readIntent(storage, prefix + intent.operationId)
  if (
    !sameOwner(owner, stored.owner) ||
    stored.partId !== intent.partId ||
    stored.body !== intent.body ||
    stored.kind !== intent.kind ||
    stored.productId !== intent.productId
  )
    throw new Error(
      'Correction recovery record does not match; do not send a new correction.',
    )
  return stored
}

function allIntents(storage: Storage): PartCorrectionIntent[] {
  const intents: PartCorrectionIntent[] = []
  for (let index = 0; index < storage.length; index++) {
    const key = storage.key(index)
    if (key?.startsWith(prefix)) intents.push(readIntent(storage, key))
  }
  return intents
}

export function listPartCorrectionIntents(
  storage: Storage,
  owner: CorrectionOwner,
): PartCorrectionIntent[] {
  if (!validOwner(owner))
    throw new Error('A complete administrator identity is required.')
  return allIntents(storage).filter(
    (intent) =>
      owner.userId === intent.owner.userId &&
      owner.identityProvider === intent.owner.identityProvider,
  )
}

export async function preparePartCorrection(
  storage: Storage,
  owner: CorrectionOwner,
  partId: number,
  request: CorrectionRequest,
): Promise<PartCorrectionIntent> {
  return prepareIntent(storage, owner, partId, request)
}

export async function preparePartCorrectionCopy(
  storage: Storage,
  owner: CorrectionOwner,
  sourcePartId: number,
  productId: number,
  request: CorrectionRequest,
): Promise<PartCorrectionIntent> {
  if (
    !validOwner(owner) ||
    !id(sourcePartId) ||
    !id(productId) ||
    !validBody(request) ||
    !request.expectedProductIds.includes(productId)
  )
    throw new Error(
      'The selected product must be in the confirmed linked-product scope.',
    )
  return prepareIntent(storage, owner, sourcePartId, request, productId)
}

async function prepareIntent(
  storage: Storage,
  owner: CorrectionOwner,
  partId: number,
  request: CorrectionRequest,
  productId?: number,
): Promise<PartCorrectionIntent> {
  if (!validOwner(owner) || !id(partId) || !validBody(request))
    throw new Error('Invalid correction request or administrator identity.')
  const savedOwner = { ...owner }
  const body = JSON.stringify(request)
  if (new TextEncoder().encode(body).length > 65536)
    throw new Error('Correction request exceeds the size limit.')
  const intent: PartCorrectionIntent =
    productId === undefined
      ? {
          version: 1,
          operationId: crypto.randomUUID().toLowerCase(),
          partId,
          owner: savedOwner,
          body,
        }
      : {
          version: 1,
          operationId: crypto.randomUUID().toLowerCase(),
          partId,
          owner: savedOwner,
          body,
          kind: 'copy',
          productId,
        }
  if (!validIntent(intent))
    throw new Error('Invalid correction recovery record.')
  return withIntentLock(storage, () => {
    if (allIntents(storage).some((item) => item.partId === partId))
      throw new Error(
        'A correction recovery record already exists for this part. Resolve it before another correction.',
      )
    const key = prefix + intent.operationId
    if (storage.getItem(key) !== null)
      throw new Error('Correction identifier already exists.')
    try {
      storage.setItem(key, JSON.stringify(intent))
      requireStored(storage, savedOwner, intent)
      window.dispatchEvent(new Event(recoveryChangedEvent))
    } catch (error) {
      throw new Error(
        'Correction recovery storage could not be verified. A record may exist; review it before proceeding.',
        { cause: error },
      )
    }
    return intent
  })
}

export async function retryPartCorrection(
  storage: Storage,
  owner: CorrectionOwner,
  intent: PartCorrectionIntent,
): Promise<CorrectionOutcome> {
  const saved = requireStored(storage, owner, intent)
  const origin = import.meta.env.VITE_API_ORIGIN ?? ''
  const path =
    saved.kind === 'copy'
      ? `/api/corrections/admin/parts/${saved.partId}/products/${saved.productId}/copies/${saved.operationId}`
      : `/api/corrections/admin/parts/${saved.partId}/operations/${saved.operationId}`
  let response: Response
  try {
    response = await fetch(`${origin}${path}`, {
      method: saved.kind === 'copy' ? 'POST' : 'PUT',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: saved.body,
    })
  } catch (error) {
    throw new Error(
      'Correction outcome is uncertain. Retain the record and review it before retrying.',
      { cause: error },
    )
  }
  if (!response.ok)
    throw new Error(
      `Correction request failed (${response.status}). Retain the record; a delayed request may still arrive.`,
    )
  let value: unknown
  try {
    value = await response.json()
  } catch (error) {
    throw new Error(
      'Invalid correction response. The outcome is uncertain; retain the record.',
      { cause: error },
    )
  }
  const outcome = responseOutcome(value, saved, false)
  if (!outcome)
    throw new Error(
      'Invalid correction response. The outcome is uncertain; retain the record.',
    )
  return outcome
}

export function correctionRequest(
  intent: PartCorrectionIntent,
): CorrectionRequest {
  if (!validIntent(intent))
    throw new Error('Invalid correction recovery record.')
  return parseBody(intent.body)
}

export async function cancelPartCorrection(
  storage: Storage,
  owner: CorrectionOwner,
  intent: PartCorrectionIntent,
): Promise<CorrectionOutcome> {
  const saved = requireStored(storage, owner, intent)
  const origin = import.meta.env.VITE_API_ORIGIN ?? ''
  const path =
    saved.kind === 'copy'
      ? `/api/corrections/admin/parts/${saved.partId}/products/${saved.productId}/copies/${saved.operationId}/cancel`
      : `/api/corrections/admin/parts/${saved.partId}/operations/${saved.operationId}/cancel`
  let response: Response
  try {
    response = await fetch(`${origin}${path}`, {
      method: 'POST',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: saved.body,
    })
  } catch (error) {
    throw new Error(
      'Cancellation outcome is uncertain. Retain the record and retry cancellation.',
      { cause: error },
    )
  }
  if (!response.ok)
    throw new Error(
      `Cancellation failed (${response.status}). Retain the record; a delayed request may still arrive.`,
    )
  let value: unknown
  try {
    value = await response.json()
  } catch (error) {
    throw new Error('Invalid cancellation response. Retain the record.', {
      cause: error,
    })
  }
  const outcome = responseOutcome(value, saved, true)
  if (!outcome)
    throw new Error('Invalid cancellation response. Retain the record.')
  requireStored(storage, owner, intent)
  return outcome
}

function responseOutcome(
  value: unknown,
  intent: PartCorrectionIntent,
  cancellation: boolean,
): CorrectionOutcome | null {
  if (
    !record(value) ||
    typeof value.operationId !== 'string' ||
    value.operationId.toLowerCase() !== intent.operationId
  )
    return null
  if (intent.kind === 'copy') {
    const validBase =
      value.sourcePartId === intent.partId &&
      value.productId === intent.productId
    if (!validBase) return null
    if (cancellation)
      return (value.status === 'cancelled' && value.partId === null) ||
        (value.status === 'committed' && id(value.partId))
        ? value.status
        : null
    if (value.status === 'cancelled' && value.partId === null)
      return 'cancelled'
    return id(value.partId) && value.status === undefined ? 'committed' : null
  }
  if (value.partId !== intent.partId) return null
  if (cancellation)
    return value.status === 'committed' || value.status === 'cancelled'
      ? value.status
      : null
  return value.status === undefined ? 'committed' : null
}

export async function acknowledgePartCorrection(
  storage: Storage,
  owner: CorrectionOwner,
  intent: PartCorrectionIntent,
  outcome: CorrectionOutcome,
): Promise<void> {
  const current = await cancelPartCorrection(storage, owner, intent)
  if (current !== outcome)
    throw new Error(
      'Correction outcome changed. Review it before acknowledging.',
    )
  await withIntentLock(storage, () => {
    requireStored(storage, owner, intent)
    storage.removeItem(prefix + intent.operationId)
    if (storage.getItem(prefix + intent.operationId) !== null)
      throw new Error('Correction recovery record could not be removed.')
    window.dispatchEvent(new Event(recoveryChangedEvent))
  })
}

export function subscribeToPartCorrectionRecoveryChanges(
  listener: () => void,
): () => void {
  window.addEventListener(recoveryChangedEvent, listener)
  return () => window.removeEventListener(recoveryChangedEvent, listener)
}
