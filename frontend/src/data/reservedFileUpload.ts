import {
  beginReservedUpload,
  completeReservedUpload,
  type UploadKind,
  type UploadOwner,
} from './uploadRecovery'

function fileContent(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()
    reader.onerror = () =>
      reject(new Error('Could not read the selected file.'))
    reader.onabort = () =>
      reject(new Error('Reading the selected file was cancelled.'))
    reader.onload = () => {
      if (typeof reader.result !== 'string' || !reader.result.includes(',')) {
        reject(new Error('Could not read the selected file.'))
        return
      }
      resolve(reader.result.slice(reader.result.indexOf(',') + 1))
    }
    reader.readAsDataURL(file)
  })
}

function contentType(file: File): string {
  const extension = file.name.split('.').pop()?.toLowerCase()
  switch (extension) {
    case 'txt':
      return 'text/plain'
    case 'pdf':
      return 'application/pdf'
    case 'docx':
      return 'application/vnd.openxmlformats-officedocument.wordprocessingml.document'
    case 'jpg':
    case 'jpeg':
      return 'image/jpeg'
    case 'png':
      return 'image/png'
    default:
      throw new Error('Unsupported attachment type.')
  }
}

export async function uploadReservedFile(
  storage: Storage,
  owner: UploadOwner,
  partId: number,
  kind: UploadKind,
  file: File,
  onRequestStarting: () => void,
): Promise<void> {
  const originalBase64 = await fileContent(file)
  const type = contentType(file)
  const { intent, reservation } = await beginReservedUpload(
    storage,
    owner,
    partId,
    kind,
    onRequestStarting,
  )
  if (reservation.status !== 'Pending')
    throw new Error(
      'The upload reservation was cancelled. Check upload recovery before continuing.',
    )
  await completeReservedUpload(storage, owner, intent, {
    name: file.name,
    notes: '',
    contentType: type,
    originalBase64,
  })
}
