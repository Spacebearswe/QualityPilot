import type { Part, PartDetails } from '../types/part'
import type { Product } from '../types/product'

export interface ApprovalHistoryEntry {
  id: number
  approvalAuditId: string
  approvalTypeId: number
  eventType: string
  previousStatus: string | null
  newStatus: string
  occurredAt: string
  userDetails: string
  reason: string | null
}

export interface WorkflowAuditEntry {
  eventId: string
  submissionId: string
  eventType: 'Submission' | 'Decision' | 'Correction'
  stepKey: string | null
  previousStatus: string | null
  newStatus: string | null
  userDetails: string
  occurredAt: string
  reason: string | null
}

export interface WorkflowSubmission {
  submissionId: string
  partId: number
  isCurrent: boolean
  rowVersion: string
  isPartLocked: boolean
  isUsable: boolean
  steps: {
    key: string
    name: string
    reviewerRoles: string[]
    locksPartWhenApproved: boolean
    status: string
  }[]
}

export interface CurrentPartSubmission {
  partId: number
  submission: WorkflowSubmission | null
}

export interface WorkflowDecisionResult {
  changed: boolean
  submission: WorkflowSubmission
}

export interface PartPicture {
  id: number
  name: string
  createdAt: string
  replacedByPictureId: number
}

export interface PartDocument {
  id: number
  name: string
  createdAt: string
  replacedByDocumentId: number
}

const apiOrigin = import.meta.env.VITE_API_ORIGIN ?? ''

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${apiOrigin}/api${path}`, {
    headers: { 'Content-Type': 'application/json' },
    ...init,
  })
  if (!response.ok) {
    const body = await response.json().catch(() => null)
    throw new Error(body?.message ?? `Request failed (${response.status})`)
  }
  return response.status === 204 ? (undefined as T) : response.json()
}

async function uploadAttachment(
  kind: 'documents' | 'pictures',
  partId: number,
  file: File,
): Promise<void> {
  const form = new FormData()
  form.append('Name', file.name)
  form.append('Notes', '')
  form.append('PartId', String(partId))
  form.append('File', file)
  const response = await fetch(`${apiOrigin}/api/${kind}/upload-multipart`, {
    method: 'POST',
    body: form,
  })
  if (!response.ok) {
    const body = await response.json().catch(() => null)
    throw new Error(body?.message ?? `Request failed (${response.status})`)
  }
}

export const partsApi = {
  listAll: () => request<Part[]>('/product-parts'),
  pictures: (partId: number) =>
    request<PartPicture[]>(`/product-parts/${partId}/pictures`),
  pictureUrl: (pictureId: number) =>
    `${apiOrigin}/api/pictures/${pictureId}/content`,
  documents: (partId: number) =>
    request<PartDocument[]>(`/product-parts/${partId}/documents`),
  documentThumbnailUrl: (documentId: number) =>
    `${apiOrigin}/api/documents/${documentId}/thumbnail`,
  documentContentUrl: (documentId: number) =>
    `${apiOrigin}/api/documents/${documentId}/content`,
  approvalHistory: (partId: number) =>
    request<ApprovalHistoryEntry[]>(`/approvals/parts/${partId}/history`),
  workflowAudit: (partId: number) =>
    request<WorkflowAuditEntry[]>(`/workflow/parts/${partId}/audit`),
  currentSubmission: (partId: number) =>
    request<CurrentPartSubmission>(`/workflow/parts/${partId}/submission`),
  contentToken: (partId: number) =>
    request<{ partId: number; contentToken: string }>(
      `/workflow/parts/${partId}/content-token`,
    ),
  submitForApproval: (
    partId: number,
    requestId?: string,
    expectedContentToken?: string,
  ) =>
    request<WorkflowSubmission>(`/workflow/parts/${partId}/submit`, {
      method: 'POST',
      body: JSON.stringify({ reason: null, requestId, expectedContentToken }),
    }),
  decideApproval: (
    submissionId: string,
    rowVersion: string,
    stepKey: string,
    status: 'Ok' | 'Stop' | 'Pending',
    reason: string | null,
  ) =>
    request<WorkflowDecisionResult>(
      `/workflow/submissions/${encodeURIComponent(submissionId)}/decide`,
      {
        method: 'POST',
        body: JSON.stringify({ rowVersion, stepKey, status, reason }),
      },
    ),
  uploadProductSheet: (partId: number, file: File) =>
    uploadAttachment('documents', partId, file),
  uploadPicture: (partId: number, file: File) =>
    uploadAttachment('pictures', partId, file),
  link: (id: number, productId: number) =>
    request<void>(`/product-parts/${id}/products/${productId}`, {
      method: 'PUT',
    }),
  listForProduct: (productId: number) =>
    request<Part[]>(`/products/${productId}/parts`),
  createForProduct: (productId: number, details: PartDetails) =>
    request<Part>(`/products/${productId}/parts`, {
      method: 'POST',
      body: JSON.stringify(details),
    }),
  update: (id: number, details: PartDetails) =>
    request<void>(`/product-parts/${id}`, {
      method: 'PUT',
      body: JSON.stringify(details),
    }),
  remove: (id: number) =>
    request<void>(`/product-parts/${id}`, { method: 'DELETE' }),
  productsOf: (id: number) =>
    request<Product[]>(`/product-parts/${id}/products`),
  unlink: (id: number, productId: number) =>
    request<void>(`/product-parts/${id}/products/${productId}`, {
      method: 'DELETE',
    }),
}
