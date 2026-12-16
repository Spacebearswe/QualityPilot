import { IconButton, SvgIcon } from '@mui/material'

type Props = {
  label: string
  onClick: () => void
  disabled?: boolean
  expanded?: boolean
}

export function ApprovalSettingsButton({
  label,
  onClick,
  disabled,
  expanded,
}: Props) {
  return (
    <IconButton
      aria-label={label}
      aria-expanded={expanded}
      disabled={disabled}
      onClick={onClick}
      sx={{
        bgcolor: 'common.white',
        border: 1,
        borderColor: 'divider',
        borderRadius: 1,
      }}
    >
      <SvgIcon>
        <path d="M19.14 12.94a7.8 7.8 0 0 0 0-1.88l2.03-1.58a.5.5 0 0 0 .12-.64l-1.92-3.32a.5.5 0 0 0-.61-.22l-2.39.96a7.03 7.03 0 0 0-1.63-.94l-.36-2.54a.49.49 0 0 0-.49-.42h-3.84a.49.49 0 0 0-.49.42l-.36 2.54c-.6.24-1.14.56-1.63.94l-2.39-.96a.49.49 0 0 0-.61.22L2.65 8.84a.49.49 0 0 0 .12.64L4.8 11.06a7.8 7.8 0 0 0 0 1.88l-2.03 1.58a.5.5 0 0 0-.12.64l1.92 3.32c.12.21.37.3.61.22l2.39-.96c.49.38 1.03.7 1.63.94l.36 2.54c.04.24.24.42.49.42h3.84c.25 0 .45-.18.49-.42l.36-2.54c.6-.24 1.14-.56 1.63-.94l2.39.96c.23.08.49-.01.61-.22l1.92-3.32a.5.5 0 0 0-.12-.64l-2.03-1.58zM12 15.5a3.5 3.5 0 1 1 0-7 3.5 3.5 0 0 1 0 7z" />
      </SvgIcon>
    </IconButton>
  )
}
