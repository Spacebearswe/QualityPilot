import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'
import { partsApi, type WorkflowSubmission } from '../data/partsApi'
import { productsApi } from '../data/productsApi'
import { PartsPage } from './PartsPage'

vi.mock('../data/partsApi', () => ({
  partsApi: {
    listForProduct: vi.fn(),
    currentSubmission: vi.fn(),
    approvalHistory: vi.fn(),
    workflowAudit: vi.fn(),
    pictures: vi.fn(),
    documents: vi.fn(),
    decideApproval: vi.fn(),
    update: vi.fn(),
    uploadPicture: vi.fn(),
  },
}))
vi.mock('../data/productsApi', () => ({ productsApi: { get: vi.fn() } }))

const part = {
  id: 3,
  name: 'Seal',
  description: '',
  manufacturer: '',
  designation: '',
  applicationDate: '2025-03-15T10:30:00.000Z',
}
function makeSubmission(): WorkflowSubmission {
  return {
    submissionId: 'submission-1',
    partId: 3,
    isCurrent: true,
    rowVersion: 'first',
    isPartLocked: false,
    isUsable: false,
    steps: ['Applied', 'Technical', 'Environmental'].map((name) => ({
      key: name.toLowerCase(),
      name,
      reviewerRoles: ['approver', 'admin'],
      locksPartWhenApproved: name === 'Applied',
      status: 'Pending',
    })),
  }
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(productsApi.get).mockResolvedValue({
    ...part,
    id: 7,
    name: 'Valve',
  })
  vi.mocked(partsApi.listForProduct).mockResolvedValue([part])
  vi.mocked(partsApi.approvalHistory).mockResolvedValue([])
  vi.mocked(partsApi.workflowAudit).mockResolvedValue([])
  vi.mocked(partsApi.pictures).mockResolvedValue([])
  vi.mocked(partsApi.documents).mockResolvedValue([])
})

it('lets an approver open a part and approve it without edit access', async () => {
  const user = userEvent.setup()
  let submission = makeSubmission()
  vi.mocked(partsApi.currentSubmission).mockImplementation(async () => ({
    partId: 3,
    submission,
  }))
  vi.mocked(partsApi.decideApproval).mockImplementation(async () => {
    submission = {
      ...submission,
      rowVersion: 'second',
      steps: submission.steps.map((step) =>
        step.key === 'applied' ? { ...step, status: 'Ok' } : step,
      ),
    }
    return { changed: true, submission }
  })
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['approver']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'View Seal' }))
  const details = screen.getByRole('region', { name: 'Part details: Seal' })
  expect(
    within(details).getByRole('heading', { name: 'Seal' }),
  ).toBeInTheDocument()
  expect(
    await within(details).findByText('No product sheet uploaded.'),
  ).toBeInTheDocument()
  expect(
    screen.queryByRole('button', { name: 'Edit Seal' }),
  ).not.toBeInTheDocument()
  expect(
    await within(details).findByRole('img', { name: 'Applied: Pending' }),
  ).toHaveTextContent('Applied')
  expect(
    within(details).getByRole('img', { name: 'Technical: Pending' }),
  ).toHaveTextContent('Technical')
  expect(
    within(details).getByRole('img', { name: 'Environment: Pending' }),
  ).toHaveTextContent('Environment')
  expect(within(details).getByRole('button', { name: 'Return' })).toBeDisabled()
  expect(
    within(details).getByRole('button', { name: 'Pending' }),
  ).toBeDisabled()
  expect(within(details).getByRole('button', { name: 'Stop' })).toBeEnabled()
  expect(
    within(details).queryByRole('button', { name: 'Approval settings' }),
  ).not.toBeInTheDocument()
  expect(
    within(details).queryByRole('heading', { name: 'Review approval' }),
  ).not.toBeInTheDocument()
  await user.click(
    await within(details).findByRole('button', { name: 'Forward' }),
  )
  await user.click(
    within(details).getByRole('button', { name: 'Confirm decision' }),
  )
  expect(
    await within(details).findByText('Applied decision recorded: Ok.'),
  ).toBeInTheDocument()
  expect(partsApi.decideApproval).toHaveBeenCalledWith(
    'submission-1',
    'first',
    'applied',
    'Ok',
    null,
  )
  await waitFor(() =>
    expect(
      within(details).getByRole('button', { name: 'Return' }),
    ).toBeEnabled(),
  )
  expect(
    within(details).getByRole('img', { name: 'Applied: Ok' }),
  ).toHaveTextContent('Ok')
})

it('explains that an unsubmitted part cannot yet be reviewed', async () => {
  const user = userEvent.setup()
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission: null,
  })
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['approver']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'View Seal' }))
  const details = screen.getByRole('region', { name: 'Part details: Seal' })
  expect(
    await within(details).findByText('This part has not been submitted.'),
  ).toBeInTheDocument()
  expect(
    within(details).getByRole('button', { name: 'Forward' }),
  ).toBeDisabled()
  expect(partsApi.decideApproval).not.toHaveBeenCalled()
})

it('shows part details without approval controls to a reader', async () => {
  const user = userEvent.setup()
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission: makeSubmission(),
  })
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['reader']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'View Seal' }))
  const details = screen.getByRole('region', { name: 'Part details: Seal' })
  expect(within(details).getByText(/Manufacturer:/)).toBeInTheDocument()
  expect(
    within(details).queryByRole('heading', { name: 'Review approval' }),
  ).not.toBeInTheDocument()
  expect(
    within(details).queryByRole('button', { name: 'Forward' }),
  ).not.toBeInTheDocument()
})

it('keeps the submitted administrator editor read-only while review remains available', async () => {
  const user = userEvent.setup()
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission: makeSubmission(),
  })
  render(<PartsPage productId={7} onBack={vi.fn()} canEdit roles={['admin']} />)
  await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
  expect(await screen.findByRole('button', { name: 'Forward' })).toBeEnabled()
  expect(
    screen.queryByRole('heading', { name: 'Review approval' }),
  ).not.toBeInTheDocument()
  await user.click(screen.getByRole('button', { name: 'Approval settings' }))
  expect(
    screen.getByRole('heading', { name: 'Review approval' }),
  ).toBeInTheDocument()
  expect(
    screen.queryByRole('img', { name: 'Applied: Pending' }),
  ).toBeInTheDocument()
  await user.click(
    screen.getByRole('button', { name: 'Close approval settings' }),
  )
  expect(screen.getByRole('textbox', { name: 'Name' })).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
  expect(screen.getByRole('button', { name: 'Forward' })).toBeEnabled()
  expect(partsApi.decideApproval).not.toHaveBeenCalled()
})

it.each(['editor', 'admin'])(
  'protects submitted text and attachments for %s',
  async (role) => {
    const user = userEvent.setup()
    const submission = makeSubmission()
    submission.steps[0].status = 'Ok'
    submission.isPartLocked = true
    vi.mocked(partsApi.currentSubmission).mockResolvedValue({
      partId: 3,
      submission,
    })
    render(<PartsPage productId={7} onBack={vi.fn()} canEdit roles={[role]} />)
    await user.click(await screen.findByRole('button', { name: 'Edit Seal' }))
    expect(
      await screen.findByText(/This part has been submitted/),
    ).toBeInTheDocument()
    for (const name of ['Name', 'Description', 'Manufacturer', 'Designation'])
      expect(screen.getByRole('textbox', { name })).toBeDisabled()
    expect(screen.getByLabelText(/Application date and time/)).toBeDisabled()
    expect(screen.getByLabelText('Picture file').closest('label')).toHaveClass(
      'Mui-disabled',
    )
    expect(
      screen.getByLabelText('Product sheet file').closest('label'),
    ).toHaveClass('Mui-disabled')
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
    expect(partsApi.update).not.toHaveBeenCalled()
    expect(partsApi.uploadPicture).not.toHaveBeenCalled()
  },
)

it('allows an administrator to decide in order and refreshes the table and audit', async () => {
  const user = userEvent.setup()
  let submission = makeSubmission()
  vi.mocked(partsApi.currentSubmission).mockImplementation(async () => ({
    partId: 3,
    submission,
  }))
  vi.mocked(partsApi.decideApproval).mockImplementation(
    async (_id, _version, key, status) => {
      submission = {
        ...submission,
        rowVersion: `${key}-new`,
        isPartLocked: key === 'applied' || submission.isPartLocked,
        steps: submission.steps.map((step) =>
          step.key === key ? { ...step, status } : step,
        ),
      }
      return { changed: true, submission }
    },
  )
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['admin']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'History Seal' }))
  const dialog = screen.getByRole('dialog', { name: 'Approval history: Seal' })
  await user.click(
    within(dialog).getByRole('button', { name: 'Show approval lists' }),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Approval settings' }),
  )
  await waitFor(() =>
    expect(
      within(dialog).getByRole('button', { name: 'Applied: set Ok' }),
    ).toBeEnabled(),
  )
  expect(
    within(dialog).getByRole('button', { name: 'Technical: set Stop' }),
  ).toBeDisabled()
  await user.click(
    within(dialog).getByRole('button', { name: 'Applied: set Ok' }),
  )
  expect(within(dialog).getByText(/permanently locks/)).toBeInTheDocument()
  await user.type(
    within(dialog).getByLabelText('Decision reason (optional)'),
    'Reviewed',
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Confirm decision' }),
  )
  expect(
    await within(dialog).findByText('Applied decision recorded: Ok.'),
  ).toBeInTheDocument()
  expect(partsApi.decideApproval).toHaveBeenCalledWith(
    'submission-1',
    'first',
    'applied',
    'Ok',
    'Reviewed',
  )
  await waitFor(() =>
    expect(
      within(dialog).getByRole('button', { name: 'Technical: set Stop' }),
    ).toBeEnabled(),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Technical: set Stop' }),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Confirm decision' }),
  )
  expect(
    await within(dialog).findByText('Technical decision recorded: Stop.'),
  ).toBeInTheDocument()
  expect(partsApi.decideApproval).toHaveBeenLastCalledWith(
    'submission-1',
    'applied-new',
    'technical',
    'Stop',
    null,
  )
  expect(
    within(dialog).getByRole('button', { name: 'Environment: set Ok' }),
  ).toBeDisabled()
  await waitFor(() =>
    expect(vi.mocked(partsApi.workflowAudit).mock.calls.length).toBeGreaterThan(
      1,
    ),
  )
  await user.click(within(dialog).getByRole('button', { name: 'Close' }))
  const table = await screen.findByRole('table', { name: 'Parts' })
  expect(
    await within(table).findByRole('img', { name: 'Applied: Ok' }),
  ).toBeInTheDocument()
  expect(
    within(table).getByRole('img', { name: 'Technical: Stop' }),
  ).toBeInTheDocument()
})

it('reports a conflict without optimistic approval and refreshes status', async () => {
  const user = userEvent.setup()
  const submission = makeSubmission()
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission,
  })
  vi.mocked(partsApi.decideApproval).mockRejectedValue(
    new Error('The submission has changed'),
  )
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['admin']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'History Seal' }))
  const dialog = screen.getByRole('dialog')
  await user.click(
    within(dialog).getByRole('button', { name: 'Approval settings' }),
  )
  await waitFor(() =>
    expect(
      within(dialog).getByRole('button', { name: 'Applied: set Stop' }),
    ).toBeEnabled(),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Applied: set Stop' }),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Confirm decision' }),
  )
  expect(
    await within(dialog).findByText(
      /Decision could not be confirmed: The submission has changed/,
    ),
  ).toHaveTextContent('may have succeeded or be delayed')
  await waitFor(() =>
    expect(
      vi.mocked(partsApi.currentSubmission).mock.calls.length,
    ).toBeGreaterThan(1),
  )
  expect(within(dialog).getByText('Applied: Pending')).toBeInTheDocument()
})

it('prevents confirming a decision after the submission version changes', async () => {
  const user = userEvent.setup()
  let submission = makeSubmission()
  vi.mocked(partsApi.currentSubmission).mockImplementation(async () => ({
    partId: 3,
    submission,
  }))
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={false}
      roles={['admin']}
    />,
  )
  await user.click(await screen.findByRole('button', { name: 'History Seal' }))
  const dialog = screen.getByRole('dialog')
  await user.click(
    within(dialog).getByRole('button', { name: 'Approval settings' }),
  )
  await waitFor(() =>
    expect(
      within(dialog).getByRole('button', { name: 'Applied: set Ok' }),
    ).toBeEnabled(),
  )
  await user.click(
    within(dialog).getByRole('button', { name: 'Applied: set Ok' }),
  )
  submission = { ...submission, rowVersion: 'new-version' }
  await user.click(
    within(dialog).getByRole('button', { name: 'Refresh review status' }),
  )
  expect(
    await within(dialog).findByText(/The submission changed/),
  ).toBeInTheDocument()
  expect(
    within(dialog).getByRole('button', { name: 'Confirm decision' }),
  ).toBeDisabled()
  expect(partsApi.decideApproval).not.toHaveBeenCalled()
})

it.each([
  ['reader', false],
  ['editor', true],
  ['admin', true],
])('applies %s review permissions', async (role, canEdit) => {
  const user = userEvent.setup()
  vi.mocked(partsApi.currentSubmission).mockResolvedValue({
    partId: 3,
    submission: makeSubmission(),
  })
  render(
    <PartsPage
      productId={7}
      onBack={vi.fn()}
      canEdit={canEdit}
      roles={[role]}
    />,
  )
  if (role === 'editor') {
    await screen.findByRole('button', { name: 'Edit Seal' })
    expect(
      screen.queryByRole('button', { name: 'History Seal' }),
    ).not.toBeInTheDocument()
  } else {
    await user.click(
      await screen.findByRole('button', { name: 'History Seal' }),
    )
    expect(
      screen.queryByRole('heading', { name: 'Review approval' }),
    ).not.toBeInTheDocument()
    expect(!!screen.queryByRole('button', { name: 'Approval settings' })).toBe(
      role === 'admin',
    )
    if (role === 'admin') {
      await user.click(
        screen.getByRole('button', { name: 'Approval settings' }),
      )
      expect(
        screen.getByRole('heading', { name: 'Review approval' }),
      ).toBeInTheDocument()
    }
  }
})
