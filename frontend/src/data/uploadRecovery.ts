export type UploadKind = 'Document' | 'Picture'
export type UploadOwner = { userId: string; identityProvider: string }
export type UploadIntent = {
  version: 1
  reservationId: string
  partId: number
  kind: UploadKind
  owner: UploadOwner
}
export type UploadReservation = {
  partId: number
  reservationId: string
  kind: UploadKind
  status: 'Pending' | 'Completed' | 'Cancelled'
  attachmentId: number | null
}
export type UploadReservationPage = {
  items: UploadReservation[]
  nextOffset: number | null
}
export type UploadContent = {
  name: string
  notes: string
  contentType: string
  originalBase64: string
}

const prefix = 'qualitypilot.upload-intent.v1.'
const apiOrigin = import.meta.env.VITE_API_ORIGIN ?? ''
const guidPattern =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function validOwner(value: unknown): value is UploadOwner {
  return (
    isRecord(value) &&
    typeof value.userId === 'string' &&
    value.userId.trim().length > 0 &&
    typeof value.identityProvider === 'string' &&
    value.identityProvider.trim().length > 0
  )
}

function validIntent(value: unknown): value is UploadIntent {
  return (
    isRecord(value) &&
    value.version === 1 &&
    typeof value.reservationId === 'string' &&
    guidPattern.test(value.reservationId) &&
    value.reservationId !== '00000000-0000-0000-0000-000000000000' &&
    Number.isSafeInteger(value.partId) &&
    typeof value.partId === 'number' &&
    value.partId > 0 &&
    (value.kind === 'Document' || value.kind === 'Picture') &&
    validOwner(value.owner)
  )
}

function readIntent(storage: Storage, key: string): UploadIntent {
  const value = storage.getItem(key)
  if (value === null) throw new Error('An upload recovery record disappeared.')
  let parsed: unknown
  try {
    parsed = JSON.parse(value)
  } catch {
    throw new Error(
      'An upload recovery record is invalid. Do not retry the upload.',
    )
  }
  if (!validIntent(parsed) || key !== prefix + parsed.reservationId)
    throw new Error(
      'An upload recovery record is invalid. Do not retry the upload.',
    )
  return parsed
}

function sameOwner(left: UploadOwner, right: UploadOwner): boolean {
  return (
    left.userId === right.userId &&
    left.identityProvider === right.identityProvider
  )
}

function requireStored(
  storage: Storage,
  intent: UploadIntent,
  owner: UploadOwner,
): void {
  if (
    !validIntent(intent) ||
    !validOwner(owner) ||
    !sameOwner(intent.owner, owner)
  )
    throw new Error('The upload does not belong to the current user.')
  const stored = readIntent(storage, prefix + intent.reservationId)
  if (
    stored.partId !== intent.partId ||
    stored.kind !== intent.kind ||
    !sameOwner(stored.owner, owner)
  )
    throw new Error('The upload recovery record does not match.')
}

function parseReservation(
  value: unknown,
  intent: Pick<UploadIntent, 'partId' | 'reservationId' | 'kind'>,
): UploadReservation {
  if (
    !isRecord(value) ||
    value.partId !== intent.partId ||
    typeof value.reservationId !== 'string' ||
    value.reservationId.toLowerCase() !== intent.reservationId ||
    value.kind !== intent.kind ||
    (value.status !== 'Pending' &&
      value.status !== 'Cancelled' &&
      value.status !== 'Completed') ||
    (value.status === 'Completed'
      ? typeof value.attachmentId !== 'number' ||
        !Number.isSafeInteger(value.attachmentId) ||
        value.attachmentId <= 0
      : value.attachmentId !== null)
  )
    throw new Error(
      'Invalid upload reservation response. The upload outcome is uncertain.',
    )
  return {
    partId: intent.partId,
    reservationId: intent.reservationId,
    kind: intent.kind,
    status: value.status,
    attachmentId:
      typeof value.attachmentId === 'number' ? value.attachmentId : null,
  }
}

async function call(
  intent: UploadIntent,
  method: 'GET' | 'PUT' | 'DELETE' | 'POST',
  content?: UploadContent,
): Promise<UploadReservation> {
  const path = `/api/workflow/parts/${intent.partId}/upload-reservations/${intent.reservationId}`
  const suffix =
    method === 'GET'
      ? ''
      : `/${intent.kind}${method === 'POST' ? '/complete' : ''}`
  const response = await fetch(`${apiOrigin}${path}${suffix}`, {
    method,
    cache: 'no-store',
    ...(content
      ? {
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(content),
        }
      : {}),
  })
  if (!response.ok) {
    if (method === 'PUT' && response.status === 409)
      throw new Error(
        'Reservation conflict (409). Another upload may be pending, or the request may conflict for another reason. Review this record in upload recovery; if you do not want this upload to proceed, cancel it and confirm cancellation before acknowledging it. Another user may need to resolve their own pending upload.',
      )
    if (method === 'GET' && response.status === 404)
      throw new Error(
        'Reservation not found (404). This does not prove a delayed request has stopped. If you do not want this upload to proceed, cancel it and confirm cancellation; cancellation can also fail.',
      )
    throw new Error(
      `Upload request failed (${response.status}); its outcome may be uncertain.`,
    )
  }
  return parseReservation(await response.json(), intent)
}

export function listUploadIntents(
  storage: Storage,
  owner: UploadOwner,
): UploadIntent[] {
  if (!validOwner(owner))
    throw new Error('A valid user identity is required for upload recovery.')
  const intents: UploadIntent[] = []
  for (let index = 0; index < storage.length; index++) {
    const key = storage.key(index)
    if (key?.startsWith(prefix)) {
      const intent = readIntent(storage, key)
      if (sameOwner(intent.owner, owner)) intents.push(intent)
    }
  }
  return intents
}

export async function listServerUploadReservations(
  partId: number,
  offset: number,
): Promise<UploadReservationPage> {
  if (
    !Number.isSafeInteger(partId) ||
    partId <= 0 ||
    partId > 2147483647 ||
    !Number.isSafeInteger(offset) ||
    offset < 0 ||
    offset > 1000000
  )
    throw new Error('Invalid part ID or listing offset.')
  const response = await fetch(
    `${apiOrigin}/api/workflow/parts/${partId}/upload-reservations?offset=${offset}`,
    { method: 'GET', cache: 'no-store' },
  )
  if (!response.ok)
    throw new Error(`Reservation listing failed (${response.status}).`)
  const value: unknown = await response.json()
  if (
    !isRecord(value) ||
    !Array.isArray(value.items) ||
    value.items.length > 50 ||
    !(
      value.nextOffset === null ||
      (typeof value.nextOffset === 'number' &&
        Number.isSafeInteger(value.nextOffset) &&
        value.nextOffset === offset + 50 &&
        value.nextOffset <= 1000000 &&
        value.items.length === 50)
    )
  )
    throw new Error('Invalid reservation listing response.')
  const nextOffset = value.nextOffset
  const ids = new Set<string>()
  const items = value.items.map((item: unknown) => {
    if (
      !isRecord(item) ||
      typeof item.reservationId !== 'string' ||
      !guidPattern.test(item.reservationId.toLowerCase()) ||
      item.reservationId.toLowerCase() ===
        '00000000-0000-0000-0000-000000000000' ||
      (item.kind !== 'Document' && item.kind !== 'Picture')
    )
      throw new Error('Invalid reservation listing response.')
    const reservationId = item.reservationId.toLowerCase()
    if (ids.has(reservationId))
      throw new Error('Invalid reservation listing response.')
    ids.add(reservationId)
    return parseReservation(item, {
      partId,
      reservationId,
      kind: item.kind,
    })
  })
  return { items, nextOffset }
}

export function restoreUploadIntent(
  storage: Storage,
  owner: UploadOwner,
  reservation: UploadReservation,
): UploadIntent {
  const intent: UploadIntent = {
    version: 1,
    reservationId: reservation.reservationId,
    partId: reservation.partId,
    kind: reservation.kind,
    owner: { ...owner },
  }
  if (!validIntent(intent)) throw new Error('Invalid upload recovery record.')
  const key = prefix + intent.reservationId
  if (storage.getItem(key) !== null) {
    requireStored(storage, intent, owner)
    return intent
  }
  storage.setItem(key, JSON.stringify(intent))
  requireStored(storage, intent, owner)
  return intent
}

export async function beginReservedUpload(
  storage: Storage,
  owner: UploadOwner,
  partId: number,
  kind: UploadKind,
  onRequestStarting?: () => void,
): Promise<{ intent: UploadIntent; reservation: UploadReservation }> {
  const intent: UploadIntent = {
    version: 1,
    reservationId: crypto.randomUUID().toLowerCase(),
    partId,
    kind,
    owner: { ...owner },
  }
  if (!validIntent(intent)) throw new Error('Invalid upload intent.')
  const key = prefix + intent.reservationId
  if (storage.getItem(key) !== null)
    throw new Error('Upload identifier already exists.')
  storage.setItem(key, JSON.stringify(intent))
  requireStored(storage, intent, owner)
  onRequestStarting?.()
  const reservation = await call(intent, 'PUT')
  if (reservation.status === 'Completed')
    throw new Error(
      'Unexpected completed reservation. The upload outcome is uncertain.',
    )
  return { intent, reservation }
}

export async function getUploadReservation(
  storage: Storage,
  owner: UploadOwner,
  intent: UploadIntent,
): Promise<UploadReservation> {
  requireStored(storage, intent, owner)
  return call(intent, 'GET')
}

export async function cancelReservedUpload(
  storage: Storage,
  owner: UploadOwner,
  intent: UploadIntent,
): Promise<UploadReservation> {
  requireStored(storage, intent, owner)
  const reservation = await call(intent, 'DELETE')
  if (reservation.status !== 'Cancelled')
    throw new Error(
      'Unexpected cancellation response. The upload outcome is uncertain.',
    )
  return reservation
}

export async function acknowledgeReservedUpload(
  storage: Storage,
  owner: UploadOwner,
  intent: UploadIntent,
): Promise<UploadReservation> {
  requireStored(storage, intent, owner)
  const reservation = await call(intent, 'GET')
  if (reservation.status === 'Pending')
    throw new Error(
      'The upload is still pending. Cancel it or check again before acknowledging.',
    )
  requireStored(storage, intent, owner)
  storage.removeItem(prefix + intent.reservationId)
  if (storage.getItem(prefix + intent.reservationId) !== null)
    throw new Error('The recovery record could not be removed.')
  return reservation
}

export async function completeReservedUpload(
  storage: Storage,
  owner: UploadOwner,
  intent: UploadIntent,
  content: UploadContent,
): Promise<UploadReservation> {
  requireStored(storage, intent, owner)
  const reservation = await call(intent, 'POST', content)
  if (reservation.status !== 'Completed')
    throw new Error(
      'Unexpected completion response. The upload outcome is uncertain.',
    )
  return reservation
}
