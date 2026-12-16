import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material'
import { useRef, useState } from 'react'
import { ApprovalHistory } from '../components/ApprovalHistory/ApprovalHistory'
import { ApprovalStatus } from '../components/ApprovalStatus/ApprovalStatus'
import { ApprovalWorkflow } from '../components/ApprovalDecision/ApprovalWorkflow'
import { ApprovalSubmission } from '../components/ApprovalSubmission/ApprovalSubmission'
import { BillOfMaterialsDownload } from '../components/BillOfMaterialsDownload/BillOfMaterialsDownload'
import { PartPicture } from '../components/PartPicture/PartPicture'
import { PartProductSheet } from '../components/PartProductSheet/PartProductSheet'
import { PartCorrectionPreview } from '../components/PartCorrectionPreview/PartCorrectionPreview'
import { ProductForm } from '../components/ProductForm/ProductForm'
import { ProductTable } from '../components/ProductTable/ProductTable'
import { PartCreationRecovery } from '../components/PartCreationRecovery/PartCreationRecovery'
import { UploadRecovery } from '../components\u002fUploadRecovery\u002fUploadRecovery'
import type { CorrectionOwner } from '../data/partCorrectionRecovery'
import type { UploadOwner } from '../data/uploadRecovery'
import { usePartApprovals } from '../hooks/usePartApprovals'
import { useParts, type AvailablePart } from '../hooks/useParts'
import { useProductEditor } from '../hooks/useProductEditor'
import type { Part } from '../types/part'
import { localDateTime } from '../utils/dateTime'

type PartsPageProps = {
  productId: number
  onBack: () => void
  canEdit?: boolean
  roles?: string[]
  uploadOwner?: UploadOwner | null
  correctionOwner?: CorrectionOwner | null
}

export function PartsPage({
  productId,
  onBack,
  canEdit = true,
  roles = [],
  uploadOwner,
  correctionOwner,
}: PartsPageProps) {
  const reservedUploads = import.meta.env.VITE_RESERVED_UPLOADS === 'true'
  const creationRecovery =
    import.meta.env.VITE_PART_CREATION_RECOVERY === 'true'
  const [recoveryRevision, setRecoveryRevision] = useState(0)
  const [recoveryBusy, setRecoveryBusy] = useState(false)
  const recoveryBusyRef = useRef(false)
  const [confirmCreateRetry, setConfirmCreateRetry] = useState(false)
  const {
    productName,
    parts,
    error,
    setError,
    loading,
    loadFailed,
    saving,
    retry,
    save,
    uncertainCreate,
    acknowledgeUncertainCreate,
    remove,
    pendingRemoval,
    unlink,
    removeCompletely,
    cancelRemoval,
    loadAvailable,
    linkExisting,
  } = useParts(productId, reservedUploads, uploadOwner, creationRecovery)
  const [available, setAvailable] = useState<AvailablePart[] | null>(null)
  const [historyPart, setHistoryPart] = useState<Part | null>(null)
  const [viewPartId, setViewPartId] = useState<number | null>(null)
  const viewedPart = parts.find((part) => part.id === viewPartId)
  const [bomOpen, setBomOpen] = useState(false)
  const [approvalRevision, setApprovalRevision] = useState(0)
  const [submissionBusy, setSubmissionBusy] = useState(false)
  const [decisionBusy, setDecisionBusy] = useState(false)
  const isAdmin = roles.some((role) => role.toLowerCase() === 'admin')
  const canReview = roles.some((role) =>
    ['approver', 'admin'].includes(role.toLowerCase()),
  )
  const submissionBusyRef = useRef(false)
  const approvals = usePartApprovals(parts, approvalRevision)
  const availableApprovals = usePartApprovals(
    available?.map(({ part }) => part) ?? [],
    approvalRevision,
  )
  const refreshParts = () => {
    setApprovalRevision((value) => value + 1)
    retry()
  }
  const [productSheet, setProductSheet] = useState<File | null>(null)
  const [sheetRevision, setSheetRevision] = useState(0)
  const [picture, setPicture] = useState<File | null>(null)
  const {
    editor,
    form,
    setForm,
    dateInput,
    setDateInput,
    openCreate,
    openEdit,
    submit,
    closeEditor,
    closeIfEditing,
  } = useProductEditor(
    async (currentEditor, details) => {
      if (recoveryBusyRef.current || submissionBusyRef.current) return false
      try {
        return await save(currentEditor, details, {
          productSheet,
          picture,
          onProductSheetUploaded: () => {
            setProductSheet(null)
            setSheetRevision((revision) => revision + 1)
          },
          onPictureUploaded: () => setPicture(null),
        })
      } finally {
        if (reservedUploads || creationRecovery)
          setRecoveryRevision((revision) => revision + 1)
      }
    },
    saving || recoveryBusy || submissionBusy || decisionBusy,
    setError,
  )
  const savedPart =
    editor?.mode === 'edit'
      ? parts.find((part) => part.id === editor.id)
      : undefined
  const editApproval =
    editor?.mode === 'edit' ? approvals[editor.id] : undefined
  const submittedPart =
    editApproval?.kind === 'loaded' && editApproval.submission !== null
  const hasUnsavedChanges =
    !savedPart ||
    form.name !== savedPart.name ||
    form.description !== savedPart.description ||
    form.manufacturer !== savedPart.manufacturer ||
    form.designation !== savedPart.designation ||
    dateInput !== localDateTime(savedPart.applicationDate) ||
    productSheet !== null ||
    picture !== null

  // Offer existing parts from other products first; otherwise go straight to the form.
  const startCreate = async () => {
    const others = await loadAvailable()
    if (others === null) return
    setProductSheet(null)
    setPicture(null)
    if (others.length > 0) setAvailable(others)
    else openCreate()
  }

  const chooseExisting = async (part: Part) => {
    if (await linkExisting(part)) setAvailable(null)
  }

  const removePart = async (part: Part) => {
    if (await remove(part)) closeIfEditing(part.id)
  }

  const finishRemoval = async (action: (part: Part) => Promise<boolean>) => {
    if (!pendingRemoval) return
    const { part } = pendingRemoval
    if (await action(part)) closeIfEditing(part.id)
  }

  return (
    <>
      <Button
        onClick={onBack}
        disabled={decisionBusy}
        sx={{ mb: 1, alignSelf: 'flex-start' }}
      >
        Back to products
      </Button>
      <Dialog
        open={historyPart !== null}
        onClose={() => {
          if (!decisionBusy) setHistoryPart(null)
        }}
        fullWidth
        maxWidth="md"
      >
        <DialogTitle>Approval history: {historyPart?.name}</DialogTitle>
        <DialogContent>
          {historyPart && (
            <>
              {canReview ? (
                <ApprovalWorkflow
                  key={`decision:${historyPart.id}`}
                  partId={historyPart.id}
                  roles={roles}
                  state={approvals[historyPart.id]}
                  onBusyChange={setDecisionBusy}
                  onRefresh={() => setApprovalRevision((value) => value + 1)}
                />
              ) : (
                <>
                  <Typography variant="subtitle1">Approval status</Typography>
                  <ApprovalStatus state={approvals[historyPart.id]} detailed />
                </>
              )}
              <PartPicture
                key={`picture:${historyPart.id}`}
                partId={historyPart.id}
              />
              <PartProductSheet partId={historyPart.id} />
              {isAdmin &&
                import.meta.env.VITE_PART_CORRECTION_PREVIEW === 'true' && (
                  <PartCorrectionPreview
                    key={`correction:${historyPart.id}`}
                    partId={historyPart.id}
                    owner={correctionOwner}
                    onOperationCompleted={refreshParts}
                  />
                )}
              <ApprovalHistory
                key={`history:${historyPart.id}`}
                partId={historyPart.id}
                isAdmin={isAdmin}
                revision={approvalRevision}
              />
            </>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setHistoryPart(null)} disabled={decisionBusy}>
            Close
          </Button>
        </DialogActions>
      </Dialog>
      <Stack
        direction="row"
        spacing={2}
        sx={{ mb: 3, justifyContent: 'space-between', alignItems: 'center' }}
      >
        <Box>
          <Typography variant="h4" component="h1">
            Parts
          </Typography>
          {productName && (
            <Typography color="text.secondary">
              Product: {productName}
            </Typography>
          )}
        </Box>
        <Stack direction="row" spacing={1}>
          <Button
            variant="outlined"
            onClick={() => setBomOpen(true)}
            disabled={loading || loadFailed}
          >
            Bill of materials
          </Button>
          {canEdit && (
            <Button
              variant="contained"
              onClick={startCreate}
              disabled={
                loading ||
                loadFailed ||
                saving ||
                submissionBusy ||
                decisionBusy
              }
            >
              Add part
            </Button>
          )}
        </Stack>
      </Stack>
      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}
      {canEdit && uncertainCreate && (
        <Alert severity="warning" sx={{ mb: 2 }}>
          A part creation may have succeeded. Refresh and inspect the product's
          parts before considering another create. A missing part does not prove
          a delayed request has stopped. No attachment uploads were started.
          This pause is lost when leaving or reloading this page.
          <Button onClick={refreshParts} disabled={saving || loading}>
            Refresh parts
          </Button>
          <Button onClick={() => setConfirmCreateRetry(true)} disabled={saving}>
            Review create retry risk
          </Button>
        </Alert>
      )}
      {canEdit && creationRecovery && (
        <PartCreationRecovery
          key={`${recoveryRevision}:${uploadOwner?.identityProvider ?? ''}:${uploadOwner?.userId ?? ''}`}
          owner={uploadOwner ?? null}
          busy={saving || recoveryBusy}
          onBusyChange={(value) => {
            recoveryBusyRef.current = value
            setRecoveryBusy(value)
          }}
          onRefreshParts={refreshParts}
          onAcknowledged={(intent) => {
            if (intent.productId === productId && editor?.mode === 'create') {
              setProductSheet(null)
              setPicture(null)
              closeEditor()
            }
          }}
        />
      )}
      {canEdit && uploadOwner !== undefined && (
        <UploadRecovery
          key={recoveryRevision}
          owner={uploadOwner}
          reservedUploads={reservedUploads}
          parts={parts}
          onAcknowledged={(intent) => {
            if (editor?.mode === 'edit' && editor.id === intent.partId) {
              if (intent.kind === 'Document') setProductSheet(null)
              else setPicture(null)
            }
          }}
        />
      )}
      <Stack direction="row" spacing={1} sx={{ mb: 1, alignItems: 'center' }}>
        <Typography variant="body2">
          Circles: Applied, Technical, Environment. Green: Ok; yellow: current
          Pending; red: Stop; grey: not yet active, not submitted or
          unavailable. A black border marks the current approval. Hover for
          details.
        </Typography>
        <Button
          size="small"
          onClick={() => setApprovalRevision((value) => value + 1)}
        >
          Refresh status
        </Button>
      </Stack>
      <Box
        sx={{
          display: 'flex',
          flexDirection: { xs: 'column', md: 'row' },
          flex: '1 0 12rem',
          minHeight: 0,
          gap: 3,
          alignItems: { xs: 'stretch', md: 'flex-start' },
        }}
      >
        <ProductTable
          label="Parts"
          products={parts}
          approvals={approvals}
          editor={editor}
          canEdit={canEdit}
          loading={loading}
          loadFailed={loadFailed}
          saving={saving || submissionBusy || decisionBusy}
          onRetry={refreshParts}
          onEdit={(part) => {
            setProductSheet(null)
            setPicture(null)
            openEdit(part)
          }}
          onRemove={removePart}
          onSelect={!canEdit || canReview ? setHistoryPart : undefined}
          onView={!canEdit ? (part) => setViewPartId(part.id) : undefined}
          selectLabel="History"
        />
        {!canEdit && viewedPart && (
          <Paper
            component="section"
            aria-label={`Part details: ${viewedPart.name}`}
            variant="outlined"
            sx={{ p: 3, width: { xs: '100%', md: 400 }, flexShrink: 0 }}
          >
            <Typography component="h2" variant="h6" sx={{ mb: 2 }}>
              {viewedPart.name}
            </Typography>
            <Typography variant="body2">
              Description: {viewedPart.description}
            </Typography>
            <Typography variant="body2">
              Manufacturer: {viewedPart.manufacturer}
            </Typography>
            <Typography variant="body2">
              Designation: {viewedPart.designation}
            </Typography>
            <Typography variant="body2">
              Application date and time:{' '}
              {localDateTime(viewedPart.applicationDate)}
            </Typography>
            {canReview ? (
              <ApprovalWorkflow
                key={`view-decision:${viewedPart.id}`}
                partId={viewedPart.id}
                roles={roles}
                state={approvals[viewedPart.id]}
                onBusyChange={setDecisionBusy}
                onRefresh={() => setApprovalRevision((value) => value + 1)}
              />
            ) : (
              <>
                <Typography variant="subtitle1">Approval status</Typography>
                <ApprovalStatus state={approvals[viewedPart.id]} detailed />
              </>
            )}
            <PartPicture
              key={`picture:${viewedPart.id}`}
              partId={viewedPart.id}
            />
            <PartProductSheet partId={viewedPart.id} />
            {isAdmin &&
              import.meta.env.VITE_PART_CORRECTION_PREVIEW === 'true' && (
                <PartCorrectionPreview
                  key={`correction:${viewedPart.id}`}
                  partId={viewedPart.id}
                  owner={correctionOwner}
                  onOperationCompleted={refreshParts}
                />
              )}
            <ApprovalHistory
              key={`history:${viewedPart.id}`}
              partId={viewedPart.id}
              isAdmin={isAdmin}
              revision={approvalRevision}
            />
            <Button disabled={decisionBusy} onClick={() => setViewPartId(null)}>
              Close part
            </Button>
          </Paper>
        )}
        {canEdit && editor && (
          <ProductForm
            entityName="part"
            headingContent={
              editor.mode === 'edit' ? (
                <>
                  {submittedPart && (
                    <Alert severity="info">
                      This part has been submitted. Text and attachments cannot
                      be changed here; an approved change workflow is not yet
                      available.
                    </Alert>
                  )}
                  {canReview &&
                  !hasUnsavedChanges &&
                  !saving &&
                  !submissionBusy &&
                  !recoveryBusy ? (
                    <ApprovalWorkflow
                      key={`edit-decision:${editor.id}`}
                      partId={editor.id}
                      roles={roles}
                      state={approvals[editor.id]}
                      onBusyChange={setDecisionBusy}
                      onRefresh={() =>
                        setApprovalRevision((value) => value + 1)
                      }
                    />
                  ) : (
                    <>
                      <Typography variant="subtitle1">
                        Approval status
                      </Typography>
                      <ApprovalStatus state={approvals[editor.id]} detailed />
                      {canReview && (
                        <Typography variant="body2">
                          Save or discard changes before reviewing the submitted
                          part.
                        </Typography>
                      )}
                    </>
                  )}
                  <PartPicture
                    key={`picture:${editor.id}`}
                    partId={editor.id}
                  />
                  <PartProductSheet
                    partId={editor.id}
                    revision={sheetRevision}
                  />
                  {isAdmin &&
                    import.meta.env.VITE_PART_CORRECTION_PREVIEW === 'true' && (
                      <PartCorrectionPreview
                        key={`correction:${editor.id}`}
                        partId={editor.id}
                        owner={correctionOwner}
                        onOperationCompleted={refreshParts}
                      />
                    )}
                  <ApprovalHistory
                    key={`history:${editor.id}`}
                    partId={editor.id}
                    isAdmin={isAdmin}
                    revision={approvalRevision}
                  />
                </>
              ) : null
            }
            beforeActions={
              editor.mode === 'edit' ? (
                <ApprovalSubmission
                  key={`submission:${editor.id}`}
                  partId={editor.id}
                  partName={savedPart?.name ?? form.name}
                  status={approvals[editor.id]}
                  dirty={hasUnsavedChanges}
                  disabled={
                    saving || recoveryBusy || submissionBusy || decisionBusy
                  }
                  onBusyChange={(value) => {
                    submissionBusyRef.current = value
                    setSubmissionBusy(value)
                  }}
                  onRefresh={() => setApprovalRevision((value) => value + 1)}
                />
              ) : null
            }
            editor={editor}
            form={form}
            setForm={setForm}
            dateInput={dateInput}
            setDateInput={setDateInput}
            saving={saving || recoveryBusy || submissionBusy || decisionBusy}
            contentReadOnly={submittedPart}
            onSubmit={submit}
            onCancel={() => {
              setProductSheet(null)
              setPicture(null)
              closeEditor()
            }}
            extraFields={
              <Box>
                <Typography component="p">Product sheet</Typography>
                <Button
                  component="label"
                  variant="outlined"
                  disabled={saving || submittedPart}
                >
                  Select file
                  <input
                    type="file"
                    accept=".pdf,.txt,.docx"
                    aria-label="Product sheet file"
                    hidden
                    onChange={(event) => {
                      setProductSheet(event.target.files?.[0] ?? null)
                      event.target.value = ''
                    }}
                  />
                </Button>
                <Typography
                  component="span"
                  sx={{ ml: 1, overflowWrap: 'anywhere' }}
                >
                  {productSheet?.name ?? 'No file has been selected'}
                </Typography>
                <Typography component="p" sx={{ mt: 2 }}>
                  Picture
                </Typography>
                <Button
                  component="label"
                  variant="outlined"
                  disabled={saving || submittedPart}
                >
                  Select file
                  <input
                    type="file"
                    accept=".jpg,.jpeg,.png"
                    aria-label="Picture file"
                    hidden
                    onChange={(event) => {
                      setPicture(event.target.files?.[0] ?? null)
                      event.target.value = ''
                    }}
                  />
                </Button>
                <Typography
                  component="span"
                  sx={{ ml: 1, overflowWrap: 'anywhere' }}
                >
                  {picture?.name ?? 'No file has been selected'}
                </Typography>
              </Box>
            }
          />
        )}
      </Box>
      <Dialog
        open={bomOpen}
        onClose={() => setBomOpen(false)}
        fullWidth
        maxWidth="lg"
      >
        <DialogTitle>
          Bill of materials{productName ? `: ${productName}` : ''}
        </DialogTitle>
        <DialogContent>
          <Typography variant="body2" sx={{ mb: 1 }}>
            Parts linked to this product. Approval sorting: Stop, not submitted,
            Pending, Ok; unavailable statuses are last. Statuses do not verify
            current part content.
          </Typography>
          <Button onClick={() => setApprovalRevision((value) => value + 1)}>
            Refresh approval statuses
          </Button>
          <ProductTable
            label="Bill of materials"
            products={parts}
            approvals={approvals}
            editor={null}
            loading={loading}
            loadFailed={loadFailed}
            saving={saving}
            onRetry={refreshParts}
            onEdit={() => {}}
            onRemove={() => {}}
            showActions={false}
          />
        </DialogContent>
        <DialogActions>
          <BillOfMaterialsDownload productId={productId} />
          <Button onClick={() => setBomOpen(false)}>Close</Button>
        </DialogActions>
      </Dialog>
      <Dialog
        open={available !== null}
        onClose={() => setAvailable(null)}
        fullWidth
        maxWidth="sm"
      >
        <DialogTitle>Add part</DialogTitle>
        <DialogContent
          sx={{ display: 'flex', flexDirection: 'column', minHeight: 0 }}
        >
          <DialogContentText>
            Using an existing part shares its details, attachments and current
            approvals with all products that use it. Changes to the shared part
            or its approvals affect every linked product.
          </DialogContentText>
          {error && (
            <Alert severity="error" sx={{ mt: 1 }}>
              {error}
            </Alert>
          )}
          <TableContainer
            role="region"
            aria-label="Available parts"
            tabIndex={0}
            sx={{ overflow: 'auto', maxHeight: '55dvh', mt: 1 }}
          >
            <Table stickyHeader aria-label="Available parts">
              <TableHead>
                <TableRow>
                  <TableCell>Part</TableCell>
                  <TableCell>Used in products</TableCell>
                  <TableCell>Approval status</TableCell>
                  <TableCell>Action</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {available?.map(({ part, products }) => (
                  <TableRow key={part.id}>
                    <TableCell>
                      {part.name}
                      <Typography variant="body2" color="text.secondary">
                        {[part.manufacturer, part.designation]
                          .filter(Boolean)
                          .join(', ')}
                      </Typography>
                    </TableCell>
                    <TableCell>
                      {products.length
                        ? products.map((product) => product.name).join(', ')
                        : 'Not used by any products'}
                    </TableCell>
                    <TableCell>
                      <ApprovalStatus state={availableApprovals[part.id]} />
                    </TableCell>
                    <TableCell>
                      <Button
                        size="small"
                        disabled={saving}
                        aria-label={`Use ${part.name}`}
                        onClick={() => void chooseExisting(part)}
                      >
                        Use shared part
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAvailable(null)} disabled={saving}>
            Cancel
          </Button>
          <Button
            variant="contained"
            onClick={() => {
              setAvailable(null)
              openCreate()
            }}
            disabled={saving}
          >
            Create new part
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog
        open={confirmCreateRetry}
        onClose={() => setConfirmCreateRetry(false)}
      >
        <DialogTitle>Allow another part creation?</DialogTitle>
        <DialogContent>
          <DialogContentText>
            Inspect the product's parts first. Even if the part is not visible,
            the earlier request could still arrive and create it later. Allowing
            another create can produce duplicates; this does not cancel or
            verify the previous request.
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmCreateRetry(false)}>
            Keep paused
          </Button>
          <Button
            onClick={() => {
              acknowledgeUncertainCreate()
              setConfirmCreateRetry(false)
            }}
          >
            Allow another create
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={pendingRemoval !== null} onClose={cancelRemoval}>
        <DialogTitle>Part used by other products</DialogTitle>
        <DialogContent>
          <DialogContentText>
            {pendingRemoval?.part.name} is also used by:{' '}
            {pendingRemoval?.otherProducts.map((p) => p.name).join(', ')}.
            Remove it only from this product, or delete it completely?
          </DialogContentText>
        </DialogContent>
        <DialogActions>
          <Button onClick={cancelRemoval} disabled={saving}>
            Cancel
          </Button>
          <Button onClick={() => finishRemoval(unlink)} disabled={saving}>
            Unlink from this product
          </Button>
          <Button
            color="error"
            onClick={() => finishRemoval(removeCompletely)}
            disabled={saving}
          >
            Delete completely
          </Button>
        </DialogActions>
      </Dialog>
    </>
  )
}
